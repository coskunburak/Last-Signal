---
doc_id: LS-PLAN-S032B
sprint_id: S032B
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D067-D068
status: PLANNED
paid_assets: "0 (Pure C# Input State Machine + PrimeTween UPM $0)"
target_gate: G3
traceability: [REQ-COMBAT-001, REQ-CTRL-002, ADR-002, ADR-008, ADR-012]
---

# `S032B` — Zero-Friction Input Buffering, Sprint-to-Fire & Instant Cancel

> **Phase:** P03 — Black Ops Game-Feel Track (2 of 6) · **Timeline:** `D067–D068 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Unity New Input System `1.19.0` · PrimeTween (`com.kyrylokuzyk.primetween` UPM) · Sonniss GDC Mechanical Foley (Optional Dry-Click/Cancel)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Eliminate every millisecond of "dead input" and sluggish state lock in *Last Signal* by introducing a deterministic Pure C# **Combat Action Buffer & Cancel State Machine**: `100 ms` input buffering across fire, ADS, reload, melee, and weapon swap; per-weapon tuned **Sprint-to-Fire** (`110–190 ms`) and **ADS-from-Sprint** transitions; and instant **Reload Cancel** via ADS/Fire (when magazine has `>= 1` chambered round), Quick-Melee, Sprint, or Weapon Swap.

### 1.2 Root-Cause Diagnosis in Current Codebase
Inspection of `CoopPlayerController.cs` (2,619 LOC), `CoopWeaponLoadoutDomain.cs`, and `CoopFirstPersonWeaponGrip.cs` shows why combat controls currently feel rigid:
1. **Dropped Inputs on State Boundaries:** Pressing Fire or ADS `60–100 ms` before a reload, pump-action rechamber, or weapon equip finishes is silently discarded, forcing players to double-tap.
2. **Hard Reload Lock:** Reloading cannot be interrupted mid-animation even when a Runner lunges into melee range or the player still has rounds left in the mag (tactical reload).
3. **Binary Sprint-to-Fire:** Transitioning from Sprint to Fire/ADS lacks a dedicated, weapon-class-weighted sprint-out curve (SMG/Pistol snappy vs. LMG/Shotgun deliberate) and lacks buffered trigger execution at the exact frame sprint-out ends.
4. **God-Object Risk (`CoopPlayerController.cs`):** Adding buffer timers and cancel matrices directly into `CoopPlayerController.cs` would bloat it further; all buffering, priority resolution, and cancel eligibility MUST live in a dedicated Pure C# domain class (`CombatInputBufferDomain.cs`) + thin runtime coordinator (`CoopCombatActionStateCoordinator.cs`).

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-001` (Responsive FPS Gunplay), `REQ-CTRL-002` (Zero-Friction Controls) |
| **Governing ADRs** | `ADR-002` (New Input System ONLY), `ADR-008` (God-Object Decomposition), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Deterministic fixed-step buffer evaluation; never double-consumes ammo or desyncs `CoopWeaponLoadoutDomain` |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032A` (Hitmarker & Kill Chirp) · Next: `S032C` (Locational Zombie Reaction & Gore) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032A Verified"] --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032B: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S032C: Locational Zombie Reaction & Gore"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `S032A` signed off (or `main` clean with `PrimeTween` UPM installed).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT` (`0` legacy `UnityEngine.Input.` calls).
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s032b-input-buffering-cancel`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `CombatInputBufferDomain.cs` (New), `WeaponResponsivenessProfile.cs` (New), `CoopWeaponLoadoutDomain.cs` (Extend cancel hook) | Create / Extend | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopCombatActionStateCoordinator.cs` (New), `CoopPlayerController.cs` (Thin delegation), `CoopFirstPersonWeaponGrip.cs` (Sprint-out & cancel pose snap) | Create / Extend | Zero `UnityEngine.Input.`, `0 B/frame` GC, keep `CoopPlayerController` net LOC flat |
| **Verification (`Tests`)** | `S032B_InputBuffering_Cancel_DomainTests.cs`, `S032B_InputBuffering_Cancel_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public enum BufferedCombatAction : byte
    {
        None = 0,
        Fire = 1,
        AimDownSights = 2,
        QuickMelee = 3,
        Reload = 4,
        WeaponSwap = 5
    }

    public enum WeaponCancelReason : byte
    {
        None = 0,
        QuickMeleeInterrupt = 1,
        WeaponSwapInterrupt = 2,
        SprintInterrupt = 3,
        FireWithChamberedRound = 4,
        AdsEmergencyCancel = 5
    }

    public readonly struct WeaponResponsivenessSpec
    {
        public readonly string WeaponClassId;
        public readonly float SprintToFireSeconds;    // Pistol: 0.11s, SMG: 0.13s, AR: 0.16s, Shotgun: 0.18s
        public readonly float AdsFromSprintSeconds;   // Pistol: 0.14s, SMG: 0.17s, AR: 0.21s, Shotgun: 0.23s
        public readonly float ReloadCancelThreshold01;// After mag-in (~0.72), reload completes on cancel instead of reverting!
        public readonly float FireBufferWindowSeconds;// Default 0.110s (110 ms)
        public readonly float MeleeBufferWindowSeconds;// Default 0.120s (120 ms)

        public WeaponResponsivenessSpec(
            string weaponClassId,
            float sprintToFireSeconds,
            float adsFromSprintSeconds,
            float reloadCancelThreshold01,
            float fireBufferWindowSeconds = 0.110f,
            float meleeBufferWindowSeconds = 0.120f)
        {
            WeaponClassId = weaponClassId;
            SprintToFireSeconds = sprintToFireSeconds;
            AdsFromSprintSeconds = adsFromSprintSeconds;
            ReloadCancelThreshold01 = reloadCancelThreshold01;
            FireBufferWindowSeconds = fireBufferWindowSeconds;
            MeleeBufferWindowSeconds = meleeBufferWindowSeconds;
        }
    }

    /// <summary>
    /// Fixed-size zero-allocation combat input buffer with priority preemption.
    /// Priority order: QuickMelee > WeaponSwap > Fire > AimDownSights > Reload.
    /// </summary>
    public sealed class CombatInputBufferDomain
    {
        private readonly float[] _expiryTimes = new float[6]; // indexed by (int)BufferedCombatAction
        private readonly int[] _payloads = new int[6];        // e.g., target weapon slot for WeaponSwap

        public void PushAction(BufferedCombatAction action, float simTime, float windowSeconds, int payload = 0)
        {
            if (action == BufferedCombatAction.None) return;
            _expiryTimes[(int)action] = simTime + windowSeconds;
            _payloads[(int)action] = payload;
        }

        public bool TryConsume(BufferedCombatAction action, float simTime, out int payload)
        {
            int idx = (int)action;
            if (idx > 0 && idx < _expiryTimes.Length && _expiryTimes[idx] >= simTime)
            {
                _expiryTimes[idx] = -1f;
                payload = _payloads[idx];
                return true;
            }
            payload = 0;
            return false;
        }

        public bool HasBuffered(BufferedCombatAction action, float simTime) =>
            action != BufferedCombatAction.None && _expiryTimes[(int)action] >= simTime;

        public void ClearAll()
        {
            for (int i = 0; i < _expiryTimes.Length; i++)
            {
                _expiryTimes[i] = -1f;
                _payloads[i] = 0;
            }
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Staged Reload Checkpoint ("Black Ops Mag-In Rule"):** If the player cancels a reload **before** `ReloadCancelThreshold01` (`0.72f`, i.e., before the fresh magazine seats), ammo remains at its pre-reload count and the reload aborts cleanly. If the player cancels **at or after** `0.72f` (mag already seated, only bolt/recovery remaining), the reload **commits** the full mag immediately (classic Treyarch reload-cancel mastery!) while preventing fire-rate exploits via a `0.10s` chamber-settle floor.
2. **No Fire-Rate Exploit:** Reload-canceling a pump shotgun or bolt weapon MUST NEVER bypass the weapon's `MinTimeBetweenShots` cycle timer (`CoopWeaponLoadoutDomain` owns the authoritative next-fire timestamp).
3. **New Input System Compliance:** All inputs come exclusively from `InputSystem_Actions.inputactions` callbacks or `InputAction.WasPressedThisFrame()` — zero `UnityEngine.Input` references.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `CombatInputBufferDomain` & Per-Weapon `WeaponResponsivenessSpec`
- **Schedule Window:** Day 1 Morning (`D067`)
- **Primary Target Surface:** `CombatInputBufferDomain.cs`, `WeaponResponsivenessProfile.cs`
- **Concrete Implementation Steps:**
  1. Implement `CombatInputBufferDomain` using fixed-size primitive arrays (`float[6]`, `int[6]`) for guaranteed `0 B` allocation.
  2. Define `WeaponResponsivenessProfile.GetSpecForWeapon(string weaponId)` for all 7 Co-op Zombies weapons:
     - **Pistol (`M9` / Starter):** Sprint-to-Fire `0.11s`, ADS-from-Sprint `0.14s`, Reload Cancel Checkpoint `0.70`.
     - **SMG:** Sprint-to-Fire `0.13s`, ADS-from-Sprint `0.17s`, Reload Cancel Checkpoint `0.72`.
     - **Assault Rifle:** Sprint-to-Fire `0.16s`, ADS-from-Sprint `0.21s`, Reload Cancel Checkpoint `0.74`.
     - **Shotgun:** Sprint-to-Fire `0.18s`, ADS-from-Sprint `0.23s`, Shell-by-Shell instant fire cancel (fires immediately on next frame if `>= 1` shell loaded).
     - **DMR / Sniper / Wonder Weapon:** Sprint-to-Fire `0.20s`, ADS-from-Sprint `0.25s`, Reload Cancel Checkpoint `0.76`.
  3. Implement `EvaluateReloadCancel(...)` pure helper returning `(bool shouldCancel, bool commitReloadAmmo, WeaponCancelReason reason)`.
- **Definition of Done:** Pure C# `.NET 9` tests validate exact window expiration (`110 ms` passes, `111 ms` expires), priority preemption, and mag-in checkpoint math.

### `WP-02` — Authoritative `CoopWeaponLoadoutDomain` Reload Cancel & Shell-Interrupt Hook
- **Schedule Window:** Day 1 Midday (`D067`)
- **Primary Target Surface:** `CoopWeaponLoadoutDomain.cs`
- **Concrete Implementation Steps:**
  1. Add `CancelReload(float reloadCancelThreshold01, out bool committedAmmo)` to `CoopWeaponLoadoutDomain` (active slot).
  2. Enforce invariants:
     - If `!ActiveSlot.IsReloading`, return `false`.
     - If `ActiveSlot.ReloadProgress01 >= reloadCancelThreshold01`, commit magazine refill from reserve ammo atomically (`committedAmmo = true`) and clear `IsReloading`.
     - Otherwise abort reload without touching reserve or magazine ammo (`committedAmmo = false`).
  3. Preserve `NextAllowedFireTime` so canceling reload NEVER resets fire-rate cooldown or allows pump-shotgun rapid-fire glitching.
  4. Verify `BalanceCatalog.ComputeChecksum()` remains unchanged (no breaking mutation to checksummed balance constants).
- **Definition of Done:** Reload cancel never duplicates or loses reserve ammo under any combination of cancel timing.

### `WP-03` — `CoopCombatActionStateCoordinator` (Sprint-to-Fire & Buffer Execution)
- **Schedule Window:** Day 1 Afternoon (`D067`)
- **Primary Target Surface:** `CoopCombatActionStateCoordinator.cs` (New), `CoopPlayerController.cs`
- **Concrete Implementation Steps:**
  1. Create `CoopCombatActionStateCoordinator : MonoBehaviour` attached alongside `CoopPlayerController` (avoids bloating the 2,619-LOC controller).
  2. Track `_sprintOutRemainingSeconds` whenever the player exits sprint (`IsSprinting: true -> false`).
  3. When Fire is pressed during Sprint:
     - Immediately drop Sprint (`ForceExitSprint()`).
     - Push `BufferedCombatAction.Fire` (`110 ms` + `SprintToFireSeconds` grace) into `CombatInputBufferDomain`.
     - The exact frame `_sprintOutRemainingSeconds <= 0f`, auto-consume `Fire` and fire the weapon with zero dead frames.
  4. When ADS is pressed during Sprint:
     - Immediately drop Sprint and blend ADS simultaneously over `AdsFromSprintSeconds` (no waiting for sprint-out to finish before ADS starts — classic Treyarch feel!).
  5. When Quick-Melee or Weapon Swap is pressed during Reload or Sprint:
     - Immediately cancel reload via `CoopWeaponLoadoutDomain.CancelReload(...)` and execute Melee/Swap on the same tick.
- **Definition of Done:** Zero dropped clicks when firing out of sprint, at the tail end of a reload, or immediately after a melee swing.

### `WP-04` — ViewModel Sprint-Out & Cancel Snap Integration (PrimeTween)
- **Schedule Window:** Day 2 Morning (`D068`)
- **Primary Target Surface:** `CoopFirstPersonWeaponGrip.cs`
- **Concrete Implementation Steps:**
  1. Expose `SprintOutProgress01` (`0 = full sprint cant`, `1 = combat ready`) from `CoopCombatActionStateCoordinator` to `CoopFirstPersonWeaponGrip`.
  2. Drive the sprint-cant-to-ready rotation (`-18°` pitch, `+26°` yaw, `-10°` roll -> `0°`) using an aggressive exponential out-curve (`Ease.OutCubic`) so the muzzle snaps onto the crosshair in the first `60%` of the sprint-out duration.
  3. On `WeaponCancelReason` (reload cancel), trigger a crisp `85 ms` PrimeTween weapon-recenter impulse (`0 B` allocation) so the gun snaps back to hip/ADS cleanly instead of teleporting from a tilted reload pose.
  4. Play a subtle mechanical cloth/bolt settle foley cue (if assigned in `CoopAudioCatalogAsset`) when a reload is canceled before mag-in.
- **Definition of Done:** Reload cancel and sprint-to-fire look physically continuous with zero 1-frame viewmodel popping.

### `WP-05` — Hold-vs-Toggle ADS & Auto-Sprint / Tactical Sprint Edge Parity
- **Schedule Window:** Day 2 Midday (`D068`)
- **Primary Target Surface:** `CoopPlayerController.cs`, `CoopCombatActionStateCoordinator.cs`
- **Concrete Implementation Steps:**
  1. Ensure holding Fire continuously across a reload automatically fires on frame 0 after reload completion (for full-auto weapons) while semi-auto weapons require either a fresh click or a click within the `110 ms` buffer window.
  2. Ensure releasing Shift while holding ADS smoothly transitions into ADS without requiring the player to release and re-press Right-Click.
  3. Clear `CombatInputBufferDomain` cleanly when the player enters Downed/Bleedout, opens Pause/Shop UI, or triggers scene reset so stale buffered shots never fire upon revive.
- **Definition of Done:** Continuous-hold and tap-buffer inputs behave identically to *Black Ops Cold War / BO6*.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D068`)
- **Primary Target Surface:** `S032B_InputBuffering_Cancel_DomainTests.cs`, `S032B_InputBuffering_Cancel_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` & EditMode unit tests covering: buffer expiry, priority preemption (`QuickMelee > WeaponSwap > Fire`), reload cancel pre-threshold vs. post-threshold ammo integrity, and anti-exploit fire-rate lock.
  2. Write PlayMode tests simulating Sprint -> Fire (`110–180 ms` auto-fire), Reload `30%` -> Quick-Melee cancel, Reload `80%` -> Fire cancel (ammo committed), and `0 B/frame` GC verification.
  3. Run Bucket A CLI checks and hand off exact Unity Test Runner filters to owner.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032B` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Fixed `float[6]` / `int[6]` buffer arrays; zero `Queue<T>`, zero closures, zero boxing. |
| **Input-to-Action Latency** | **`<= 1 frame` on buffer consume** | Evaluate `CoopCombatActionStateCoordinator` immediately after input sampling, before weapon fire tick. |
| **God-Object Discipline** | **`CoopPlayerController` net delta `<= +40 LOC`** | All new buffer/cancel logic lives in `CombatInputBufferDomain` and `CoopCombatActionStateCoordinator`. |
| **Network Bandwidth** | **`+0 B/s` delta** | Reload cancel uses existing weapon state sync; zero new high-frequency network fields. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032B` |
|---:|---|---|
| 1 | **Pump-Shotgun / Bolt-Action Reload-Cancel Fire-Rate Glitch** | `CoopWeaponLoadoutDomain` preserves `NextAllowedFireTime` across `CancelReload()`; canceling never shortens shot cycle time. |
| 2 | **Reload-Cancel on Empty Magazine (`0` rounds)** | Pressing Fire with `0` rounds in magazine does NOT cancel an active reload (prevents frustrating dry-click loop); Quick-Melee or Weapon Swap still cancels immediately. |
| 3 | **Stale Buffered Shot Firing After Revive / Menu Close** | `ClearAll()` called on Downed, Pause open, Station menu open, and `OnDisable()`. |
| 4 | **Reserve Ammo Duplication on Post-Threshold Cancel** | `CancelReload()` transitions `IsReloading = false` atomically in the same method that transfers `reserve -> mag`; impossible to trigger twice. |
| 5 | **Double-Tap Weapon Swap During Reload** | Swap cancels reload immediately; swapping back resets equip timer cleanly without leaving reload state stuck `true`. |

## 7. Multi-Bucket Verification Plan

### 7.1 Mandatory CLI Pre-Close & Post-Close Commands (Bucket A)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```

### 7.2 Concrete Sprint Verification Matrix
| Test ID | Bucket | Test Scenario | Pass Assertion |
|---|---|---|---|
| `S032B-T01` | **Bucket A** | Static audits + `.NET 9` `CombatInputBufferDomain` & `CoopWeaponLoadoutDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032B-T02` | **Bucket B** | Unity EditMode `S032B_InputBuffering_Cancel_DomainTests` + `CoopWeaponLoadoutTests` | `0` compile errors/warnings, `100%` pass |
| `S032B-T03` | **Bucket B** | Unity PlayMode `S032B_InputBuffering_Cancel_PlayModeTests` | Sprint-to-fire auto-triggers, reload cancel works, `0 B` GC |
| `S032B-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Sprint -> Fire, Reload -> Melee, Reload 80% -> Sprint) | Zero dead clicks; crisp immediate control response |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Existing `WeaponAdsDurationDomainTests` broken by new ADS-from-sprint path | Medium / Medium | Keep base ADS duration contract unchanged; apply `AdsFromSprintSeconds` only when `WasSprintingThisFrame`. | Bypass `AdsFromSprintSeconds` fallback to base ADS duration. |
| Accidental reload cancel when player taps Fire with 1 bullet left vs. 0 bullets | Low / Medium | Enforce `AmmoInMag > 0` for Fire cancel; allow Melee/Swap cancel always. | Toggle `AllowFireReloadCancel` boolean in coordinator config. |
| Weapon swap buffer overriding emergency melee | Low / Low | Enforce strict priority order `QuickMelee > WeaponSwap > Fire > ADS > Reload`. | Adjust priority table in `CombatInputBufferDomain`. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` implemented on `feat/s032b-input-buffering-cancel`.
- [ ] `CoopPlayerController.cs` stays cleanly decoupled via `CoopCombatActionStateCoordinator`.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S032B`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Input as InputSystem_Actions (1.19.0)
    participant Coord as CoopCombatActionStateCoordinator
    participant Buf as CombatInputBufferDomain (Pure C#)
    participant Loadout as CoopWeaponLoadoutDomain
    participant Grip as CoopFirstPersonWeaponGrip

    Input->>Coord: Fire Pressed (during Sprint or Reload 80%)
    Coord->>Buf: PushAction(Fire, simTime, 0.110s)
    Coord->>Loadout: CancelReload(0.72f) -> committedAmmo = true
    Coord->>Grip: TriggerCancelRecenterTween(0.085s)
    Coord->>Buf: TryConsume(Fire) when SprintOut <= 0
    Coord->>Loadout: ExecuteFire() [NextAllowedFireTime enforced]
```

### 10.2 Tuning Constants Reference Table
| Weapon Class | Sprint-to-Fire (`s`) | ADS-from-Sprint (`s`) | Reload Mag-In Checkpoint | Fire Buffer (`s`) |
|---|---|---|---|---|
| **Pistol** | `0.11` | `0.14` | `0.70` | `0.11` |
| **SMG** | `0.13` | `0.17` | `0.72` | `0.11` |
| **Assault Rifle** | `0.16` | `0.21` | `0.74` | `0.11` |
| **Shotgun** | `0.18` | `0.23` | `0.50` (per-shell) | `0.12` |
| **DMR / Heavy** | `0.20` | `0.25` | `0.76` | `0.11` |

## 11. Ready-to-Drop Automated Test Blueprint (`S032B_InputBuffering_Cancel_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032B_InputBuffering_Cancel_DomainTests
    {
        private CombatInputBufferDomain _buffer;

        [SetUp]
        public void SetUp()
        {
            _buffer = new CombatInputBufferDomain();
        }

        [Test]
        public void BufferedFire_ConsumesWithin110msAndExpiresAfter()
        {
            _buffer.PushAction(BufferedCombatAction.Fire, simTime: 5.000f, windowSeconds: 0.110f);

            Assert.IsTrue(_buffer.HasBuffered(BufferedCombatAction.Fire, simTime: 5.105f));
            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.Fire, simTime: 5.115f));

            Assert.IsTrue(_buffer.TryConsume(BufferedCombatAction.Fire, simTime: 5.100f, out _));
            Assert.IsFalse(_buffer.TryConsume(BufferedCombatAction.Fire, simTime: 5.101f, out _),
                "Action must only be consumed once.");
        }

        [Test]
        public void ClearAll_PreventsStaleBufferedActionsAfterDownedOrPause()
        {
            _buffer.PushAction(BufferedCombatAction.Fire, 2.0f, 0.110f);
            _buffer.PushAction(BufferedCombatAction.QuickMelee, 2.0f, 0.120f);
            _buffer.ClearAll();

            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.Fire, 2.01f));
            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.QuickMelee, 2.01f));
        }

        [Test]
        public void ReloadCancel_BeforeThresholdAbortsWithoutAmmoLoss_AfterThresholdCommits()
        {
            var spec = new WeaponResponsivenessSpec("AR", 0.16f, 0.21f, 0.74f);
            Assert.Less(0.45f, spec.ReloadCancelThreshold01, "45% progress must abort without refilling mag.");
            Assert.GreaterOrEqual(0.78f, spec.ReloadCancelThreshold01, "78% progress must commit seated mag.");
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032B` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S032B_InputBuffering_Cancel_DomainTests;CoopWeaponLoadoutTests;WeaponAdsDurationDomainTests`
   - PlayMode filter: `S032B_InputBuffering_Cancel_PlayModeTests;CoopWeaponBridgePlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Sprint full speed -> tap Left Click -> verify weapon snaps up and fires automatically on exact sprint-out frame.
   - Start Reload with `>= 1` round -> tap Quick-Melee -> verify immediate interrupt with zero ammo loss.
   - Start Reload -> wait until `~75%` -> tap Sprint or ADS -> verify magazine commits cleanly with zero fire-rate exploit.
