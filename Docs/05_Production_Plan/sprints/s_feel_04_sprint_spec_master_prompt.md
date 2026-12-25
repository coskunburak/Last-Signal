---
doc_id: LS-PLAN-SFEEL04
sprint_id: S-FEEL-04
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1 Focused Engineering Day (~6-8 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — URP Dynamic Light Envelopes)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-COMBAT-001, REQ-UI-001, REQ-PERF-003, ADR-012]
---

# `S-FEEL-04` — Muzzle Flash Corridor Strobe Illumination & Damage/Low-HP Flashlight Flicker

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-CHAR-01` (`WeaponSocketAuthoring.Muzzle`), `S-FEEL-01` (`CoopPlayerDamageFeedbackBridge`), Production Blackout Lighting (`POWER: OFFLINE`).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Turn `POWER: OFFLINE` darkness into an active combat-feel amplifier:
1. **Muzzle Flash Corridor Strobe (`CoopMuzzleStrobeController.cs`):** Firing `M9 Tact-9mm` or `M870 Pump` detonates a pooled, non-shadow-casting warm **URP Point Light** at `WeaponSocketAuthoring.Muzzle` for `55–75 ms`. The entire dark corridor, pipes, and previously hidden flanking zombies flash into stark silhouette like a camera strobe—making every shotgun blast feel thunderous.
2. **Damage & Critical-HP Flashlight Flicker (`CoopFlashlightFlickerController.cs`):** Taking a zombie hit (`OnLocalPlayerDamaged`) triggers a `0.16–0.24 s` deterministic electrical stutter/dip on the player's tactical flashlight Spot Light and volumetric beam cone. Below `30% HP`, occasional subtle micro-flickers reinforce survival tension without blinding the player.
3. **Photosensitivity Safety (`REQ-UI-001`):** When `Reduced Camera Shake / Flash` is enabled, clamp strobe peak intensity to `45%` and disable rapid multi-pulse flicker (replacing it with a single gentle dim-and-recover).

---

### 2. Mathematical Model (`TacticalLightFeelDomain.cs`)
All envelope math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):

- **Muzzle Strobe Envelope ($t \in [0, D]$):**
  - Instant rise (`0..8 ms`) to peak intensity $I_{\max}$, followed by crisp exponential decay:
    $$I(t) = I_{\max} \cdot e^{-k \cdot (t / D)}$$
    where $k = 4.2$ and $D = 0.060\text{ s}$ (`M9`) or $D = 0.080\text{ s}$ (`M870`).
  - **Calibrated Peaks:** `M9 Tact-9mm` -> `Range 11m`, `Intensity 18`, Color `#FFC278`; `M870 Pump` -> `Range 16m`, `Intensity 34`, Color `#FFA852`.
- **Deterministic Hit-Flicker Pattern:**
  - Triggered on hit (`RemainingDuration = 0.22s`). Evaluates a deterministic 3-notch electrical stutter multiplier $m(t) \in [0.15, 1.0]$ (never drops to `0.0` for more than `35ms` so the player never loses total spatial orientation).

---

### 3. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalLightFeelDomain.cs` (new)
- **Runtime:** `CoopMuzzleStrobeController.cs` (new), `CoopFlashlightFlickerController.cs` (new)
- **Tests:** `Tools/CzDomainVerify/TacticalLightFeelDomainTests.cs`, `CoopLightFeelPlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-04)
You are a Principal Unity URP Lighting & Combat Feel Engineer executing **Sprint `S-FEEL-04` — Muzzle Flash Corridor Strobe Illumination & Damage/Low-HP Flashlight Flicker** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Gate `G3`).

Your mission:
1. Implement Pure C# `TacticalLightFeelDomain.cs` (`LastSignal.CoopZombies.Domain`) computing exponential muzzle strobe envelopes and deterministic flashlight damage/low-HP flicker multipliers.
2. Implement `CoopMuzzleStrobeController.cs`: pre-allocated non-shadow-casting URP Point Light anchored to `WeaponSocketAuthoring.Muzzle` that illuminates dark corridors for `60–80ms` on every shot (`M870` stronger/wider than `M9`), disabling `Light.enabled` when intensity reaches `0` (`0 B/frame` GC).
3. Implement `CoopFlashlightFlickerController.cs`: subscribes to `CoopPlayerDamageFeedbackBridge.OnLocalPlayerDamaged` to drive a crisp `0.20s` electrical stutter on the tactical flashlight Spot Light + volumetric beam cone alpha + subtle electrical click SFX, plus occasional micro-flickers at `HP <= 30%`.
4. Respect `Reduced Camera Shake / Flash` accessibility (45% strobe cap, smooth single-dip flicker).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `TacticalLightFeelDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`LateUpdate()`. Never instantiate/destroy `Light` components; toggle `Light.enabled = false` when idle. Keep `shadows = LightShadows.None` on the muzzle strobe light to preserve frame budget.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-feel-04-muzzle-strobe-flashlight-flicker`.
2. Run Bucket A audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect `WeaponSocketAuthoring.cs`, local weapon fire events, tactical flashlight Spot Light + volumetric beam material, and `CoopPlayerDamageFeedbackBridge.cs`.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-05`)
- **WP-01:** Implement `TacticalLightFeelDomain.cs` (`MuzzleStrobeState`, `FlashlightFlickerState`, `dt` clamped `[0, 0.05]`, zero NaN).
- **WP-02:** Implement `CoopMuzzleStrobeController.cs` (cached URP Point Light, `Shadows = None`, calibrated `M9` vs `M870` presets, auto-disable at `0`).
- **WP-03:** Implement `CoopFlashlightFlickerController.cs` (hit stutter + `HP <= 30%` micro-flicker + volumetric beam alpha sync + clean reset on heal/respawn/`OnDisable()`).
- **WP-04:** Wire `Reduced Camera Shake / Flash` accessibility clamps and `#if LS_HAS_NGO` local-owner isolation for flashlight flicker.
- **WP-05:** Add `TacticalLightFeelDomainTests.cs` (`.NET 9`) and `CoopLightFeelPlayModeTests.cs` (`0 B/frame` GC, light auto-disables after strobe, clean teardown) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-05` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```