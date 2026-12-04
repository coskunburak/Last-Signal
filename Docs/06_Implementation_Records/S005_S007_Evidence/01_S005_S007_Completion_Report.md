---
doc_id: LS-IMPL-S005-S007-COMPLETION
sprints: [S005, S006, S007]
phase: P01
target_gate: G1
date: 2026-12-02
status: BUCKET_A_AND_BATCHMODE_PASS_OWNER_PLAYTEST_PENDING
---

# `S005` + `S006` + `S007` (`P01` Combat Core) — Completion & Verification Report

## 1. Files Created / Modified

### `Domain/` (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`)
- **MODIFIED** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopWeaponLoadoutDomain.cs` — Added `MechanicalReloadStage` (`Ready`, `ReserveLocked`, `MagOut`, `MagIn`, `Chambered`), per-slot 5-stage interrupt/resume (`MagOut`/`MagIn` preservation), Tactical Reload (`0.85x`, skips `Chambered`), `wpn_m870_pump` shell-by-shell loading + fire-cancel, and `QuickHands` `0.60x` multiplier.
- **MODIFIED** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs` — Added `WeaponBallisticsSpec` defaults for all 7 Co-op Zombies weapons, `DeterministicBallisticsPrng` (`SplitMix32`, `ShotId`-seeded 8-pellet spread), `DeadEye` `0.65x` spread helper, `OverclockTier >= Tier2` penetration helper, and locale-invariant `ComputeChecksum()` serialization (`CultureInfo.InvariantCulture`).

### `Runtime/` (`LastSignal.CoopZombies.Runtime`, zero `LastSignal.Runtime` ref)
- **MODIFIED** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` — Cached `ICoopWeaponDriver` delegation, `0.25s` weapon swap cooldown (`1/2/Q/Scroll`), sprint/melee reload interrupt preserving `MagOut`/`MagIn`, M870 fire-cancel, and safe fallback when unbound.
- **MODIFIED** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` — Removed `FindObjectsSortMode.None` on lines `545` & `548`, eliminating all 4 Unity `6000.5.0f1` `CS0618` deprecation warnings (`0` warnings across `LastSignal.*`).

### `Bridge/` (`LastSignal.CoopZombies.Bridge`)
- **CREATED** `Assets/LastSignal/Scripts/CoopZombies/Bridge/LastSignal.CoopZombies.Bridge.asmdef` (+ Unity `.meta`).
- **CREATED** `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs` (+ `.meta`) — Implements `ICoopWeaponDriver` verbatim, deterministic 7-weapon cadence/auto profile table, recoil kick & recovery, reload ticking, and `SphereCastNonAlloc` quick melee.
- **CREATED** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs` (+ `.meta`) — `0 B/frame` steady-state GC dual-raycast (`0.45 m` Swarm Grace + `0.45 m..MaxRange`), `DefaultSafeHitMask = ~(1 << 2) & ~(1 << 29)`, deterministic `ShotId` spread, entity dedup, and 1-target penetration (`wpn_mk14_scout` / `OverclockTier >= Tier2`).
- **CREATED** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopInputBridge.cs` (+ `.meta`) — Optional `PlayerInputReader` adapter with clean event lifecycle and safe fallback when absent.

### `Tests/CoopZombies/` (`LastSignal.CoopZombies.Tests`, `noEngineReferences: true`, `.NET 9`)
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombies/MechanicalReloadDomainTests.cs` (+ `.meta`) — 6 unit tests.
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombies/BallisticsAndSpreadDomainTests.cs` (+ `.meta`) — 5 unit tests.

### `Tests/CoopZombiesPlayMode/` (`LastSignal.CoopZombies.PlayModeTests`)
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/LastSignal.CoopZombies.PlayModeTests.asmdef` (+ `.meta`).
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopWeaponBridgePlayModeTests.cs` (+ `.meta`).
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopReloadAndSwarmGracePlayModeTests.cs` (+ `.meta`).
- **CREATED** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs` (+ `.meta`).

### `Docs/`
- **CREATED** `Docs/06_Implementation_Records/S005_S007_Evidence/01_S005_S007_Completion_Report.md` (this report) + `S005_S007_EditMode.{xml,log}` + `S005_S007_PlayMode.{xml,log}`.
- **MODIFIED** `Docs/05_Production_Plan/00_MASTER_PLAN.md` — Updated `S005`, `S006`, `S007` status to `OWNER_PLAYTEST_PENDING`.

---

## 2. Bucket A Raw Verification Output (`python3 Tools/cz-ci-run-all.py`, Exit Code: `0`)

```json
{
  "timestampUtc": "2026-12-02T14:14:46.883852+00:00",
  "steps": {
    "czS001StaticAudit": {
      "command": "python3 Tools/cz-s001-verify.py static-audit",
      "exitCode": 0,
      "result": {
        "gate": "static-audit",
        "timestampUtc": "2026-12-02T14:14:45.682441+00:00",
        "domainFilesChecked": 10,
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
        "timestampUtc": "2026-12-02T14:14:45.711200+00:00",
        "runtimeFilesChecked": 12,
        "editorFilesChecked": 2,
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
        "passed": 41,
        "skipped": 0,
        "total": 41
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

## 3. Bucket B Headless Unity `6000.5.0f1` Batchmode Verification

- **EditMode (`LastSignal.CoopZombies.Tests`, Exit Code `0`):**
  - XML ([S005_S007_EditMode.xml](S005_S007_EditMode.xml)): `result="Passed"`, `total="41"`, `passed="41"`, `failed="0"`, `skipped="0"`, `duration="0.0821725s"`
  - Log ([S005_S007_EditMode.log](S005_S007_EditMode.log)): **`0` `error CS`**, **`0` `Assets/LastSignal/.*warning CS`**
- **PlayMode (`LastSignal.CoopZombies.PlayModeTests`, Exit Code `0`):**
  - XML ([S005_S007_PlayMode.xml](S005_S007_PlayMode.xml)): `result="Passed"`, `total="5"`, `passed="5"`, `failed="0"`, `skipped="0"`, `duration="0.0842257s"`
  - Verified PlayMode scenarios:
    1. `ContinuousFullAutoFiring_60Shots_AllocatesZeroBytes` (`0 B` steady-state GC across 60 shots)
    2. `Mk14Scout_PenetratesFirstZombieAndHitsSecond_WhileM9StopsAtFirst`
    3. `Adapter_PreservesMagOutStageOnInterrupt_AndSupportsM870FireCancel`
    4. `SwarmGrace_HitsCloseRangeZombieAt030m_EvenWithWallBehind`
    5. `WeaponRuntimeAdapter_EquipsAllSevenCatalogWeapons_AndEnforcesSwapCooldown`
  - Log ([S005_S007_PlayMode.log](S005_S007_PlayMode.log)): **`0` `error CS`**, **`0` `Assets/LastSignal/.*warning CS`**, canonical `.meta` files generated for all new folders, scripts, and `.asmdef`s.

---

## 4. Bucket B Interactive Owner Playtest (`OWNER_PENDING` — 3-Minute Checklist)

Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` in Unity `6000.5.0f1`, press **Play**, and verify:
1. **`0` pink pixels** and `0` Console errors during combat.
2. **Weapon Bridge & Swap Cooldown (`S005`):** Switch between Slot 1 (`1`) and Slot 2 (`2` / `Q` / `Scroll`) — confirm smooth swap with `0.25s` cooldown guard.
3. **5-Stage Reload & M870 Fire-Cancel (`S006`):** Start reload (`R`), interrupt with Sprint (`Shift`) or Quick-Melee (`V`) mid-reload (`MagOut`/`MagIn`), press `R` to resume; buy `M870 Pump`, start shell reload, press `LMB` to fire-cancel immediately.
4. **Swarm Grace & Recoil (`S007`):** Stand chest-to-chest (`< 0.45 m`) against a zombie near a wall and verify shots register reliably; verify ADS (`RMB`) tightens spread and recoil recovers cleanly.
5. Once verified, mark `S005`, `S006`, `S007` as `COMPLETED` in `Docs/05_Production_Plan/00_MASTER_PLAN.md` and proceed to **`S008`**.
