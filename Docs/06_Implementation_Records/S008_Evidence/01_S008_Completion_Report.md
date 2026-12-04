# S008 Completion Report — MRPoly ViewModels, `CoopFirstPersonWeaponGrip` & URP Overlay Rig (Production-Hardened)

**Date:** `2026-12-04`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_PLAYTEST_PENDING` (`Bucket A PASS 52/52` · `Bucket B Headless PASS: EditMode 52/52 & PlayMode 22/22` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables & Production Audit Remediation

Following a forensic production audit of `S008` alongside `S009` compatibility, the following deliverables and 6 production-hardening upgrades were implemented and verified:

### Domain (`LastSignal.CoopZombies.Domain`)
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Extended `WeaponBallisticsSpec` with backward-compatible optional 10th constructor parameter `float adsDurationSeconds = 0.18f` (clamped to `[0.14f, 0.24f]`, `float.NaN` guarded to `0.18f`) and `GetEffectiveAdsDurationSeconds(bool hasDeadEye)` (`0.70x` with `PerkType.DeadEye`).
  - Configured all 7 `CreateDefaultV2()` weapons (`0.14f`, `0.17f`, `0.15f`, `0.21f`, `0.19f`, `0.24f`, `0.20f`) and included `AdsDurationSeconds` (`{9:F4}`) in locale-invariant `ComputeChecksum()`.

### Runtime & Bridge (`LastSignal.CoopZombies.Runtime` & `LastSignal.CoopZombies.Bridge`)
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopWeaponDriver.cs` (`ICoopWeaponDriverBinder`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs` (implements `ICoopWeaponDriverBinder` for shared `CoopWeaponLoadout` and `SetAiming`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponViewModelRig.cs`
  - Enforces Layer `29` (`FirstPersonViewmodel`), zero-alloc collider disable, `ShadowCastingMode.Off`, `receiveShadows = false`, `allowOcclusionWhenDynamic = false`.
  - Added per-weapon `AdsZoomMultiplier` calibration (`0.66f` MK14 Scout DMR → `0.86f` M9 Pistol).
  - Added zero-allocation `ApplyOverclockVisual(OverclockTier, bool)` using a reusable `MaterialPropertyBlock` (`_EmissionColor`, never mutating `sharedMaterials`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFirstPersonWeaponGrip.cs`
  - Cached rig-local `AdsSightAnchor` alignment inside `BindRig` (eliminates per-frame world-space inverse transforms).
  - Integrated 5-stage `MechanicalReloadStage` (`ReserveLocked`, `MagOut`, `MagIn`, `Chambered`) and `M870` `IsShellByShell` cant/insertion pulse (`0 B/frame` steady-state GC).
  - Added translational + rotational mouse look-sway lag, velocity-scaled walk bob, jump/land dip, sprint carry tilt, ADS-attenuated recoil kick/recovery, equip draw-up, melee impulse, and `ResetProceduralState()`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs`
  - URP Layer `29` Overlay Camera (`nearClipPlane = 0.01f`, `farClipPlane = 10f`, `renderShadows = false`, `renderPostProcessing = false`, idempotent `cameraStack` registration, `OnDestroy()` cleanup).
  - Added per-weapon `SyncFov(baseFovDegrees, adsAmount, adsZoomMultiplier)` and `ComputeViewModelFov(...)` overload.
  - Added isolated Layer `29` `ViewModelFillLight` (`LightType.Point`, `LightShadows.None`, `cullingMask = 1 << 29`) so black metallic firearms stay readable inside dark Ash Creek corners despite `PlayerFlashlight` excluding Layer `29`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs`
  - Added ADS mouse sensitivity scaling (`_adsSensitivityMultiplier = 0.60f` via `GetEffectiveMouseSensitivity()`), runtime `SetBaseFovDegrees(75f..105f)` API, firearm recoil camera punch, `ActiveMuzzleSocket` / `ActiveEjectionPort` / `ActiveViewModelRig` / `CurrentAdsAmount` accessors, and `OnWeaponAcquiredFromStation()` / `OnActiveWeaponUpgraded()`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs`
  - Wired Wall Buy, Supply Box, Overclock, and Ammo Mod purchases through `OnWeaponAcquiredFromStation()` and `OnActiveWeaponUpgraded()` for instant ViewModel equip draw-up and Overclock `MaterialPropertyBlock` refresh.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombiesHud.cs`
  - Smoothly fades hipfire crosshair during ADS (`1f - CurrentAdsAmount`) while preserving full-opacity hitmarkers.

### Editor, Generated Prefabs & Config
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS008ViewModelAuthoringMenu.cs`
  - Calibrated `MuzzleHeightRatio`, FBX-profile-verified `SightHeightRatio`, and per-weapon `AdsZoomMultiplier` across all 7 MRPoly firearms while keeping `VM_Crowbar_Proxy.prefab` (`S009`) intact.
- **Rebuilt (Unity `6000.5.0f1` `-batchmode`):**
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_m9_9mm.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_357_revolver.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_compact_45.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_m870_pump.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_ar556_carbine.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_mk14_scout.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_wpn_arc_disruptor.prefab`
  - `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_Crowbar_Proxy.prefab`
  - `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` (`8` entries)
  - `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`

### Tests (`Tests/CoopZombies` & `Tests/CoopZombiesPlayMode`)
- **Existing + Maintained:** `Assets/LastSignal/Scripts/Tests/CoopZombies/WeaponAdsDurationDomainTests.cs` (`5` tests) & all `S001–S009` domain tests (`52/52` total).
- **Expanded:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopViewModelAdsPlayModeTests.cs` (`10` `S008` PlayMode tests; `22/22` total PlayMode tests alongside `S009` melee & combat tests):
  - All 7 real generated MRPoly firearm prefabs verified for `MuzzleSocket.z > AdsSightAnchor.z`, calibrated `AdsZoomMultiplier`, and `(0.5 ± 0.002, 0.5 ± 0.002)` viewport sight alignment across `75°`, `90°`, and `105°` Base FOV;
  - 5-stage `MechanicalReloadStage` + `M870` shell-by-shell pose articulation verified with `0 B` GC over 60 continuous frames;
  - ADS sensitivity scaling, `[75°, 105°]` FOV clamping, and `MaterialPropertyBlock` zero-leak Overclock visual test;
  - Isolated Layer `29` `ViewModelFillLight` (`shadows == LightShadows.None`) idempotency test.

---

## 2. Bucket A — Offline CI Raw Output (`PASS_BUCKET_A`, Post-Unity)

Command: `python3 Tools/cz-ci-run-all.py`

```json
{
  "timestampUtc": "2026-12-04T09:30:44.116731+00:00",
  "steps": {
    "czS001StaticAudit": {
      "command": "python3 Tools/cz-s001-verify.py static-audit",
      "exitCode": 0,
      "result": {
        "gate": "static-audit",
        "timestampUtc": "2026-12-04T09:30:42.989438+00:00",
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
        "timestampUtc": "2026-12-04T09:30:43.016537+00:00",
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

## 3. Bucket B (Headless) — Unity `6000.5.0f1` Batchmode Results (`PASS`)

| Step | Exit Code | Evidence File | Verified Output |
|---|---|---|---|
| **ViewModel Authoring** | `0` | `S008_ViewModelBuild.log` | `[CoopZombies][S008] Built and registered 8 Layer 29 ViewModel prefabs into Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset.` (`8` `VM_*.prefab` + `.meta`) |
| **Arena Authoring** | `0` | `S008_ArenaBuild.log` | `[CoopZombies] Built playable Low-Poly POLYGON arena: Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity — Press PLAY in Unity to play Wave 1+!` |
| **EditMode Tests** | `0` | `S008_EditMode.xml` / `.log` | `result="Passed"`, `total="52"`, `passed="52"`, `failed="0"`, `skipped="0"` |
| **PlayMode Tests (`S008` + `S009`)** | `0` | `S008_PlayMode.xml` / `.log` | `result="Passed"`, `total="22"`, `passed="22"`, `failed="0"`, `skipped="0"` |
| **Compiler Hygiene** | `0` | All 4 `.log` files | `ZERO_COMPILER_ERRORS_AND_LASTSIGNAL_WARNINGS` |

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING`)

2-minute visual smoke checklist for `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`:
1. Open `CZ_Arena_AshCreek.unity` in Unity `6000.5.0f1` and press **Play**.
2. Walk nose-first against perimeter walls and cover crates — verify `0` weapon wall-clipping, subtle readability in dark corners (`ViewModelFillLight`), and `0` flashlight glare washout on held weapons.
3. Cycle weapons (`1` / `2` / `Q` / scroll), buy from Wall Buys / Supply Box, and upgrade at the **Overclock Workbench** — verify equip draw-up transition, Overclock `MaterialPropertyBlock` glow progression (`T1 -> T3`), and `0` pink URP pixels across all 7 firearms + Crowbar.
4. Buy `Dead-Eye` perk in East Armory (`X = 33.4`), aim (**RMB** — verify crosshair fade, ADS mouse slowdown, and tighter zoom on `AR-556`/`MK14` vs `M9`), fire (**LMB** — recoil climb + recovery), sprint (**Shift**), strafe (`A/D`), jump (**Space**), press `V` (Crowbar melee), and reload (**R** — 5-stage motion + M870 shell-by-shell roll).
