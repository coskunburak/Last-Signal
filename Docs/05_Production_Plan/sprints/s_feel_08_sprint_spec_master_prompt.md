---
doc_id: LS-PLAN-SFEEL08
sprint_id: S-FEEL-08
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 2 Focused Engineering Days (~12-14 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Pooled Ballistic Gibs, Stumps, Blood VFX & URP Decals)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-COMBAT-001, REQ-AUDIO-001, REQ-UI-001, REQ-PERF-003, ADR-012]
---

# `S-FEEL-08` — Visceral Ballistic Dismemberment, Head-Pop Explosion & Pooled Gore Overhaul (Anti-Lego Fix)

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-FEEL-05` (`LocationalHitReactionDomain`, `CoopHitConfirmationAudio`), `CoopZombieEyeGlowController`.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission (Fixing the "Linear Lego Head" Problem)
Currently, zombie head/limb detachment looks like a clean, linear Lego brick falling off—zero ballistic violence, zero crunch, zero visual payoff. `S-FEEL-08` replaces linear detachment with a **production-grade, zero-GC (`0 B/frame`) Visceral Ballistic Gore & Head-Pop System** inspired by *Killing Floor 2*, *Left 4 Dead 2*, and *Resident Evil 2 Remake*:

1. **Ballistic Head-Pop vs. Clean Detach (`DismembermentFeelDomain.cs`):**
   - High-impact fatal headshots (`M870 Pump`, close-range headshots, or overkill damage) trigger a **Ballistic Head-Pop**: the head mesh vanishes on the exact impact frame and is replaced by a **pooled ragged neck stump** + a **cone burst of `4–6` pooled irregular skull/flesh gib chunks** ejected violently along the **bullet forward direction** with randomized cone spread (`±28°`), high angular spin (`360–900°/s`), and realistic gravity/bounce—NEVER a single intact Lego head falling straight down.
   - Limb dismemberment (`LeftArm`, `RightArm`) spawns a ragged bloody shoulder/elbow stump + directional gib spray + spinning severed limb impulse aligned to the bullet vector.
2. **3-Layer Pooled Blood VFX (`CoopGoreVfxPool.cs`, `0 B/frame` GC):**
   - **Layer 1 — Instant Blood Mist Cloud:** Expanding dark-crimson mist burst at the exact impact point (catches the tactical flashlight & muzzle strobe light!).
   - **Layer 2 — Directional Arterial Exit Spray:** High-velocity blood droplets spraying out the *exit side* along the bullet trajectory, plus a brief `0.8s` arterial fountain from the neck stump as the body collapses.
   - **Layer 3 — Persistent Pooled URP Blood Decals:** Ring-buffered pool (`max 24` active URP `DecalProjector`s, FIFO recycle) projecting wet dark-crimson splatter onto the wall behind the zombie or floor beneath the stump.
3. **Close-Range Lens Blood Droplets (`< 3.5m`):**
   - Popping a zombie's head at point-blank range (`< 3.5m`) splashes `2–3` subtle, semi-transparent crimson droplets on the outer screen edges that slowly slide down and fade over `1.8s` (never obstructing the center crosshair).
4. **Tactile Crunch, Eye-Extinguish & Local Micro-Hitstop:**
   - Instantaneous **multi-layered wet melon-crunch / skull-pop SFX** (`CoopGoreAudioController`), immediate extinguishment of `CoopZombieEyeGlowController`, and a crisp `25ms` local-only ViewModel micro-hitstop + subtle camera recoil accent (NEVER mutating `Time.timeScale`).
5. **Gore Reduction / Accessibility Toggle (`REQ-UI-001`):**
   - Clean `Reduced Gore` option that swaps gibs/lens blood for subtle dark impact sparks/mist while preserving full crunch audio and gameplay readability.

---

### 2. Mathematical Model (`DismembermentFeelDomain.cs`)
All ballistic gib ejection math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):
- Given unit bullet direction $\vec{b}$, impact speed scalar $v_{\text{base}} \in [3.5, 8.5]\text{ m/s}$ (higher for `M870` than `M9`), and deterministic seed:
  - For each gib $i \in [0, N-1]$ (`N = 5` for Head-Pop, `N = 3` for Limb):
    - Compute cone-perturbed direction $\vec{d}_i = \text{Normalize}(\vec{b} + \text{up} \cdot 0.35 + \vec{\epsilon}_i)$ where $\vec{\epsilon}_i$ lies within cone half-angle $28^\circ$.
    - Ejection velocity: $\vec{v}_i = \vec{d}_i \cdot v_{\text{base}} \cdot (0.75 + 0.50 \cdot u_i)$.
    - Angular velocity: $\vec{\omega}_i \in [-720^\circ, +720^\circ]/\text{s}$ per axis.

---

### 3. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/DismembermentFeelDomain.cs` (new)
- **Runtime:** `CoopVisceralGoreController.cs` (new), `CoopGoreVfxPool.cs` (new — pooled gibs, stumps, blood particles, `24`-slot FIFO URP Decal pool), `CoopLensBloodSplatterHud.cs` (new)
- **Tests:** `Tools/CzDomainVerify/DismembermentFeelDomainTests.cs`, `CoopVisceralGorePlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-08)
You are a Principal Unity VFX, Combat Feel & Rendering Engineer executing **Sprint `S-FEEL-08` — Visceral Ballistic Dismemberment, Head-Pop Explosion & Pooled Gore Overhaul** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Gate `G3`).

## PROBLEM STATEMENT
Current zombie head/limb dismemberment looks like a clean linear Lego piece detaching with no ballistic momentum, explosion, blood spray, crunch audio, or visceral satisfaction.

## SPRINT MISSION (`S-FEEL-08`)
Replace linear detachment with a **zero-allocation (`0 B/frame` GC)** visceral ballistic gore & head-pop system:
1. Pure C# `DismembermentFeelDomain.cs` (`LastSignal.CoopZombies.Domain`) computing deterministic ballistic gib cone velocities, angular spin, overkill head-pop classification, and close-range (`< 3.5m`) lens blood intensity.
2. `CoopGoreVfxPool.cs` (100% pre-allocated pools, `0` runtime `Instantiate`/`Destroy`):
   - Pooled ragged bloody neck/limb stumps (replaces vanished head/limb cleanly).
   - Pooled irregular angular skull/flesh gib chunks (`4–6` per head-pop) launched along the bullet trajectory with spin & gravity.
   - 3-layer pooled blood VFX: instant blood mist cloud + directional arterial exit spray + `24`-slot FIFO URP `DecalProjector` pool for wall/floor blood splatters.
3. `CoopVisceralGoreController.cs`: integrates with zombie fatal headshots/dismemberment, extinguishes `CoopZombieEyeGlowController` immediately, triggers `25ms` local-only ViewModel micro-hitstop (NEVER `Time.timeScale`), and plays layered wet crunch/pop SFX.
4. `CoopLensBloodSplatterHud.cs`: point-blank (`< 3.5m`) head-pops splash `2–3` pooled edge blood droplets that slide/fade over `1.8s` (never blocking center crosshair).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`. Build lightweight procedural gib/stump meshes and URP Lit/Decal dark-crimson wet materials (`Smoothness 0.85` so flashlight/muzzle strobe glints off wet blood!) under `Assets/LastSignal/`.
- **Assembly Boundaries:** `DismembermentFeelDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC. Pre-warm all gibs, stumps, particle systems, and `24` URP Decal Projectors in `Awake()`. Recycle cleanly on zombie pool reset.
- **Performance Budget:** `<= 150` Draw Calls, `0` pink shaders, SRP Batcher compatible.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-feel-08-visceral-ballistic-dismemberment`.
2. Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).
3. Inspect existing zombie dismemberment/head-detach script, `CoopZombieEyeGlowController`, `PC_RPAsset` URP Decal Renderer Feature, and zombie object-pool reset.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
- **WP-01:** Implement `DismembermentFeelDomain.cs` (head-pop vs limb-detach rules, cone gib ejection velocities, angular spin, `< 3.5m` lens blood weight).
- **WP-02:** Implement `CoopGoreVfxPool.cs` (pre-warmed gibs, stumps, blood mist/arterial spray particles, and `24`-slot FIFO URP `DecalProjector` pool with wet crimson URP materials).
- **WP-03:** Implement `CoopVisceralGoreController.cs` replacing the old linear head-detach: hide head -> attach pooled stump -> launch `5` ballistic gibs along bullet vector -> trigger mist + arterial spray + wall/floor decal -> extinguish eye glow -> play layered wet crunch SFX + `25ms` local micro-hitstop.
- **WP-04:** Implement `CoopLensBloodSplatterHud.cs` (`< 3.5m` point-blank edge droplets fading over `1.8s`, `0 B/frame` GC) + `Reduced Gore` accessibility toggle.
- **WP-05:** Wire `#if LS_HAS_NGO` lightweight head-pop/limb-detach replication (byte zone + quantized bullet dir) so all 4 co-op players see the same visceral head-pop within `<= 80 KB/s`, and guarantee clean stump/head restoration on zombie pool recycle.
- **WP-06:** Add `DismembermentFeelDomainTests.cs` (`.NET 9`) and `CoopVisceralGorePlayModeTests.cs` (`0 B/frame` GC, FIFO decal wraparound at 25th decal, zombie pool recycle restores head cleanly) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B & Bucket C marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```