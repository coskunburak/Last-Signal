---
doc_id: LS-PLAN-SFEEL07
sprint_id: S-FEEL-07
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1 Focused Engineering Day (~8 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — 5-Stage Reload Evolution & Acoustic Cue)"
target_gate: G3
traceability: [REQ-GUN-001, REQ-UI-001, REQ-AUDIO-001, REQ-PERF-003, ADR-012]
---

# `S-FEEL-07` — 5-Stage Tactical Active Reload & Last-3-Rounds Metallic Acoustic Cue

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** Existing 5-stage reload HUD (`READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER`) & `CoopProceduralViewModelAnimator`.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Transform *Last Signal*'s existing 5-stage reload bar into a signature high-tension survival-horror mechanic:
1. **Tactical Quick-Chamber (Active Reload):** During a reload, pressing `R` a second time inside the highlighted **Sweet-Spot Window** (between `MAG IN` and `CHAMBER`, normalized progress `[0.62..0.78]`):
   - **Perfect Hit:** Instantly snaps to `CHAMBER` complete (`-30%` remaining reload time), plays a crisp metallic bolt-slap SFX, flashes the HUD bar **Tactical Gold/Green**, and injects a snappy ViewModel lock-in impulse.
   - **Fumble / Early Press:** Pressing `R` outside the sweet-spot (after a `0.25s` initial input-debounce grace period so double-tapping `R` to start doesn't punish the player!) causes a brief `+0.35s` mechanical jam/fumble with a ViewModel rattle impulse, crimson HUD flash, and metallic jam click. Only `1` active-reload attempt is allowed per reload cycle.
2. **Last-3-Rounds Metallic Acoustic Cue:** When firing with `3`, `2`, or `1` rounds remaining in the magazine, blend a subtle, ascending-pitch metallic magazine-follower ping (`pitch: 1.00 -> 1.12 -> 1.26`) into the gunshot audio so players *hear* an approaching dry mag without taking their eyes off the dark corridor.

---

### 2. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/ActiveReloadDomain.cs` (new)
- **Runtime:** `CoopActiveReloadController.cs` (new), `CoopLowAmmoAcousticCue.cs` (new), existing 5-stage reload HUD presenter (highlight sweet-spot & flash Perfect/Fumble)
- **Tests:** `Tools/CzDomainVerify/ActiveReloadDomainTests.cs`, `CoopActiveReloadPlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-07)
You are a Principal Unity Weapon Feel, UI & Audio Engineer executing **Sprint `S-FEEL-07` — 5-Stage Tactical Active Reload & Last-3-Rounds Metallic Acoustic Cue** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Gate `G3`).

Your mission:
1. Implement Pure C# `ActiveReloadDomain.cs` (`LastSignal.CoopZombies.Domain`) managing the `0.25s` start debounce, `[0.62..0.78]` sweet-spot window, single-attempt-per-reload rule, Perfect Quick-Chamber (`-30%` time), and Fumble (`+0.35s` jam penalty).
2. Wire `CoopActiveReloadController.cs` into the existing 5-stage reload (`READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER`) and HUD bar: highlight the sweet-spot zone, flash Gold/Green on Perfect + metallic bolt-slap SFX + snappy ViewModel lock impulse, or flash Crimson on Fumble + rattle impulse + jam click.
3. Implement `CoopLowAmmoAcousticCue.cs`: when firing with `<= 3` rounds remaining in magazine, layer an ascending-pitch (`1.00 -> 1.12 -> 1.26`) metallic spring/follower ping into the shot audio (`0 B/frame` GC).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `ActiveReloadDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`LateUpdate()`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-feel-07-active-reload-low-ammo-cue`.
2. Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).
3. Inspect the existing 5-stage reload state machine, reload input action (`R`), `CoopZombiesHud` reload bar, and weapon fire audio emitter.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-05`)
- **WP-01:** Implement `ActiveReloadDomain.cs` (debounce, sweet-spot evaluation, Perfect/Fumble outcomes, single-attempt lock, clean reset).
- **WP-02:** Wire `CoopActiveReloadController.cs` into weapon reload timing, `CoopProceduralViewModelAnimator` lock/rattle impulses, and `#if LS_HAS_NGO` reload completion sync.
- **WP-03:** Upgrade the 5-stage reload HUD bar to display the sweet-spot marker and Perfect/Fumble visual feedback (`0 B/frame` GC).
- **WP-04:** Implement `CoopLowAmmoAcousticCue.cs` (last-3-rounds ascending metallic ping, local owner only).
- **WP-05:** Add `ActiveReloadDomainTests.cs` (`.NET 9` — debounce, sweet-spot hit, fumble, double-attempt ignored) and `CoopActiveReloadPlayModeTests.cs` (`0 B/frame` GC) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-05` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```