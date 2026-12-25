---
doc_id: LS-PLAN-SFEEL02
sprint_id: S-FEEL-02
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1-2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Procedural UI Arcs & URP Volume)"
target_gate: G3
traceability: [REQ-UI-001, REQ-VIS-001, REQ-PERF-003, ADR-002, ADR-012]
---

# `S-FEEL-02` — 3D Directional Damage Arc HUD, Screen Claw Slash & Low-HP URP Feedback Layer

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-FEEL-01` (`CoopPlayerDamageFeedbackBus`, `DamageFeedbackEvent`, `DamageFeedbackDomain`).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Solve the "suddenly downed without warning" problem by giving the player **instant spatial threat readability** and **unmistakable low-health urgency** with `0 B/frame` GC:
1. **Live 3D-Tracking Directional Damage Arcs (`CoopDirectionalDamageArcHud`):** A pre-allocated pool of `6` curved radial HUD arcs (`~125 px` radius around screen center) that rotate in real time as the player turns their camera—continuously pointing toward the attacker's world position for `1.15s` while fading smoothly.
2. **AP (Armor) vs. HP (Health) Color Coding:** Armor-absorbed hits flash **Tactical Cyan-White (`#5CE1FF`)**; direct Health hits flash **Urgent Crimson (`#FF2424`)**.
3. **Directional Screen Claw Slash Overlay:** On HP hits, a subtle, stylized crimson claw-swipe flash appears briefly (`0.22s`) on the screen edge corresponding to the hit sector (Left/Right/Rear-Bottom) without obstructing the center crosshair.
4. **URP 17.5.0 Hit-Impact Pulse & Low-HP Heartbeat Vignette (`CoopDamagePostProcessDriver`):**
   - **Instant Hit Pulse (`0.20s`):** Brief `Chromatic Aberration` spike (`0.0 -> 0.28 -> 0.0`) + crimson vignette flash.
   - **Critical Low-HP State (`HP <= 35%`):** Continuous heartbeat-synced dark-crimson edge vignette + subtle desaturation (`Saturation: 0 -> -28`) that intensifies as HP approaches `0%`, so the player *always* knows one more hit will down them.
5. **Accessibility Parity (`REQ-UI-001`):** High-contrast arc visibility and a `Reduced Flash / Low-HP Pulse` safety clamp so photosensitive players never experience harsh strobing.

---

### 2. Mathematical Model (`DamageHudDomain.cs`)

All pure math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):

- **Live Arc Rotation Angle:** Each active pooled arc stores `AttackerWorldPos` and `RemainingLifeSec`. Every frame, recompute azimuth $\theta$ against the player's *current* forward/right vectors:
  $$\text{UiRotationZDeg} = -\theta \cdot \frac{180}{\pi}$$
  *(So an attacker directly ahead places the arc at `12 o'clock` / `0°`, right places it at `3 o'clock` / `-90°`, behind places it at `6 o'clock` / `180°`.)*
- **Arc Alpha Envelope:** Fast attack (`0.04s` ramp to `1.0`), brief hold (`0.20s`), smooth quadratic fade-out over remaining `0.90s`.
- **Low-HP Heartbeat Pulse (`HP <= 0.35`):**
  - Let urgency $u = \text{Clamp}\left(\frac{0.35 - \text{hpNorm}}{0.35}, 0, 1\right)$.
  - Heartbeat frequency scales from `1.15 Hz` (~69 BPM) at `35% HP` to `1.85 Hz` (~111 BPM) at `5% HP`.
  - Double-thump heartbeat wave:
    $$b(t) = \max\left(0, \sin(\tau f t)^6 + 0.55 \cdot \sin(\tau f t - 0.85)^6\right)$$
  - Drives URP Vignette intensity (`0.25 -> 0.25 + 0.22 * u + 0.08 * u * b(t)`) and Color Adjustments Saturation (`-5 -> -5 - 28 * u`).

---

### 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/DamageHudDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDirectionalDamageArcHud.cs` | Create | Fixed-size pool (`6` arcs), `0 B/frame` GC |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDamagePostProcessDriver.cs` | Create | Modulates cached URP Volume overrides (`Vignette`, `ChromaticAberration`, `ColorAdjustments`) |
| **UI / Assets** | `Assets/LastSignal/UI/` (procedural or crisp SVG/PNG arc & claw sprites) + `CoopZombiesHud` | Create / Wire | Zero `Resources.Load` in tick loops |
| **Tests** | `Tools/CzDomainVerify/DamageHudDomainTests.cs`, `CoopDamageHudPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

---

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — Pure C# `DamageHudDomain.cs`:** Implement `DamageArcSlotState`, `LowHpVisualState`, live azimuth-to-UI-angle conversion, arc alpha envelope, and heartbeat wave math.
- **`WP-02` — Pooled Directional Damage Arc HUD (`CoopDirectionalDamageArcHud.cs`):** Build a `6`-slot pre-allocated radial arc pool around screen center inside `CoopZombiesHud`. Subscribe to `CoopPlayerDamageFeedbackBus`, tint arcs Cyan (`AP`) vs. Crimson (`HP`), and rotate live in `LateUpdate()` with `0 B/frame` GC.
- **`WP-03` — Directional Screen Claw Slash Overlay:** Add subtle left/right/bottom edge claw-slash UI elements that briefly flash (`0.22s`) on HP damage, never blocking the center crosshair.
- **`WP-04` — URP 17.5.0 Hit-Impact & Low-HP Post-Processing (`CoopDamagePostProcessDriver.cs`):** Cache `Vignette`, `ChromaticAberration`, and `ColorAdjustments` from the scene's URP Global Volume in `Awake()` (using a clean runtime volume profile clone or dedicated high-priority Damage Volume so the base scene asset is NEVER dirtied on disk!). Drive hit-impact flash and `HP <= 35%` heartbeat vignette + desaturation smoothly, resetting to neutral on heal/revive/respawn.
- **`WP-05` — Downed / Revive / Heal Visual Reset & Accessibility Guard:** Ensure healing above `35% HP`, reviving, or respawning smoothly fades out low-HP vignette/desaturation; clamp pulse frequency/intensity when `Reduced Camera Shake / Flash` is enabled.
- **`WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits:** Verify arc pooling wraparound (7th hit recycles oldest slot cleanly), live angle tracking, low-HP threshold math, `0 B/frame` GC, and clean `OnDisable()` teardown.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-02)
You are a Principal Unity UI, URP Post-Processing & Gameplay Feel Engineer executing **Sprint `S-FEEL-02` — 3D Directional Damage Arc HUD, Screen Claw Slash & Low-HP URP Feedback Layer** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Target Gate `G3`).

Your mission is to consume `S-FEEL-01`'s `CoopPlayerDamageFeedbackBus` and deliver unmistakable visual threat readability:
1. Pure C# `DamageHudDomain.cs` (`LastSignal.CoopZombies.Domain`) for live azimuth-to-UI-angle math, arc alpha envelope, and `HP <= 35%` heartbeat curve.
2. `CoopDirectionalDamageArcHud.cs`: `6`-slot pre-allocated radial damage arc pool around screen center that tracks attacker world position live as the player turns, color-coded Cyan (`AP` armor hit) vs. Crimson (`HP` health hit).
3. Subtle directional screen-edge claw slash flash (`0.22s`) on HP damage.
4. `CoopDamagePostProcessDriver.cs`: Dedicated high-priority runtime URP Volume driving `0.20s` hit-impact `Chromatic Aberration` + crimson vignette flash, plus continuous `HP <= 35%` heartbeat vignette and subtle desaturation (NEVER dirtying the base scene Volume asset on disk).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** add custom scripts under `Assets/ThirdParty/`.
- **Assembly Boundaries:** `DamageHudDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Zero `UnityEngine.Input.` calls anywhere. Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()`. Pre-allocate all `6` arc UI instances in `Awake()`/prefab; never `Instantiate`/`Destroy` UI elements on hit.
- **Volume Asset Immutability:** Use a dedicated runtime-instantiated or separate Damage `Volume` (`weight` driven `0..1`) so `V_AshCreek_Production.asset` is NEVER modified at runtime.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-feel-02-damage-arc-lowhp-urp`.
2. Run Bucket A baseline audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect `CoopPlayerDamageFeedbackBus.cs`, `CoopZombiesHud`, and the scene's URP Global Volume setup.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Implement `DamageHudDomain.cs` in `LastSignal.CoopZombies.Domain` (live angle conversion, arc alpha envelope, `HP <= 35%` heartbeat wave).
- **WP-02:** Implement `CoopDirectionalDamageArcHud.cs` with `6` pooled radial arcs (`~125 px` radius), live camera-yaw tracking, and AP (Cyan) vs. HP (Crimson) tinting.
- **WP-03:** Add directional screen-edge claw slash flash (`0.22s`) on HP damage without obstructing center crosshair.
- **WP-04:** Implement `CoopDamagePostProcessDriver.cs` driving hit-impact `Chromatic Aberration` + vignette flash and `HP <= 35%` heartbeat vignette + desaturation cleanly on a dedicated runtime URP Volume.
- **WP-05:** Wire smooth reset on heal (`HP > 35%`), revive, and respawn; clamp pulse intensity under `Reduced Camera Shake`.
- **WP-06:** Add `DamageHudDomainTests.cs` (`.NET 9`) and `CoopDamageHudPlayModeTests.cs` (`0 B/frame` GC, pool wraparound, live rotation, low-HP reset) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if live Unity Editor is unavailable.
```