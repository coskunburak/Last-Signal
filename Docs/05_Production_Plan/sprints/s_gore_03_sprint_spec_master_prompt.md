---
doc_id: LS-PLAN-SGORE03
sprint_id: S-GORE-03
project: Project Last Signal
version: 4.0.0
date: 2026-12-15
language: en
phase: P03
days: 1-2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Pooled Arterial VFX, Expanding URP Decals & 4-Layer Crunch Audio)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-AUDIO-001, REQ-UI-001, REQ-PERF-003, ADR-012]
---

# `S-GORE-03` — Pressurized Arterial Blood Fountain, Expanding Glossy Blood Pools & 4-Layer KF2 Crunch Synthesis

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-GORE-01` (`CoopJaggedStumpPool`), `S-GORE-02` (`CoopRegionalRagdollController`, `HeadlessStumbleDomain`), `S-FEEL-04` (Muzzle Strobe & Flashlight).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission (Delivering True KF2 "Crunch" & Wet Gore Payoff)
`S-GORE-01` and `S-GORE-02` built organic stumps and physical ragdoll reactions. `S-GORE-03` delivers the **visceral audiovisual climax** that makes every head-pop and limb sever unforgettable in dark corridors:

1. **Pressurized Arterial Blood Fountain (`CoopArterialSprayPool.cs`):**
   - Attaches a pooled directional blood-spurt particle emitter directly to the **severed neck/limb stump transform** (so it physically tracks the stumbling headless body or rolling ragdoll!) pulsing rhythmically for `1.25s` with decreasing pressure (`3` heartbeat spurts).
2. **Asymmetric Ballistic Gibs + Wet Floor-Bounce Audio (`CoopBallisticGibPool.cs`):**
   - On `HeadObliterated`, launches **`8–10` pooled irregular skull/flesh gib chunks** along the bullet exit cone (`±30°`) with randomized spin (`400–900°/s`) and wet glossy crimson URP materials (`Smoothness 0.88`).
   - When gibs impact the floor/walls (`OnCollisionEnter` rate-limited, `0 B/frame` GC), they play a tiny, delayed (`0.15–0.40s` post-pop) **wet flesh plop/splat** SFX!
3. **Expanding Glossy URP Blood Pools (`CoopExpandingBloodDecalPool.cs`):**
   - `24`-slot FIFO ring-buffer of URP `DecalProjector`s (`Smoothness 0.90`, dark crimson `#3A0303` so the tactical flashlight and muzzle strobe glint off wet blood!).
   - Floor blood pools beneath collapsed corpses **organically expand** from `0.25m` to `1.35m` over `2.5s` via smooth ease-out scaling (zero allocations).
4. **4-Layer KF2 "Crunch" Audio Synthesis (`CoopGoreCrunchAudioController.cs`):**
   - Layered, millisecond-staggered zero-GC playback on head-pop / limb-sever:
     - **Layer 1 (`+0ms`):** Sub-Bass Pressure Thump (`60–120 Hz` chest punch).
     - **Layer 2 (`+0ms`):** Crisp Dry Skull/Bone Crack (high-transient snap).
     - **Layer 3 (`+18ms`):** Wet Organic Flesh Burst (juicy splatter body).
     - **Layer 4 (`+160..350ms`):** Delayed Wet Gib Floor-Drops (spatialized).
5. **Point-Blank Lens Blood & `Reduced Gore` Parity (`REQ-UI-001`):**
   - Popping a head within `< 3.5m` splashes `2–3` pooled edge blood droplets (`1.8s` slide/fade).
   - `Reduced Gore` cleanly disables arterial fountains, gibs, expanding decals, and lens blood while keeping subtle dark impact mist and crisp crunch audio.

---

### 2. Mathematical Model (`GoreAudioVfxDomain.cs`)
All timing envelopes live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):

- **Arterial Spurt Pressure Envelope ($t \in [0, 1.25]\text{ s}$):**
  $$P(t) = \left(1 - \frac{t}{1.25}\right)^{1.4} \cdot \left(0.45 + 0.55 \cdot \max\left(0, \sin(2\pi \cdot 2.4 \cdot t)\right)^2\right)$$
- **Expanding Floor Blood Pool Radius ($t \in [0, 2.5]\text{ s}$):**
  $$R(t) = R_{\min} + (R_{\max} - R_{\min}) \cdot \left(1 - \left(1 - \frac{t}{2.5}\right)^3\right)$$
  where $R_{\min} = 0.25\text{ m}$ and $R_{\max} = 1.35\text{ m}$.

---

### 3. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/GoreAudioVfxDomain.cs` (new)
- **Runtime:** `CoopArterialSprayPool.cs` (new), `CoopBallisticGibPool.cs` (new), `CoopExpandingBloodDecalPool.cs` (new), `CoopGoreCrunchAudioController.cs` (new), `CoopLensBloodSplatterHud.cs` (new/extend)
- **Tests:** `Tools/CzDomainVerify/GoreAudioVfxDomainTests.cs`, `CoopGoreVfxAudioPlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-GORE-03)
You are a Principal Unity VFX, Spatial Audio & URP Rendering Engineer executing **Sprint `S-GORE-03` — Pressurized Arterial Blood Fountain, Expanding Glossy Blood Pools & 4-Layer KF2 Crunch Synthesis** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, `CZ_Arena_AshCreek.unity`, Phase `P03`, Target Gate `G3`).

Your mission:
1. Implement Pure C# `GoreAudioVfxDomain.cs` (`LastSignal.CoopZombies.Domain`) computing pressurized arterial pulse envelopes (`1.25s`), cubic ease-out floor blood pool expansion (`0.25m -> 1.35m` over `2.5s`), and 4-layer crunch stagger timings.
2. Implement `CoopArterialSprayPool.cs`: pre-allocated blood-mist + pressurized arterial fountain emitters attached directly to severed stumps (tracking stumbling/ragdolling bodies cleanly) and detached on pool recycle.
3. Implement `CoopBallisticGibPool.cs`: pre-allocated pool of `40` irregular glossy gib chunks (`8–10` per head-pop, `4` per limb sever) with ballistic exit-cone velocity, high angular spin, and rate-limited wet floor-bounce plop SFX.
4. Implement `CoopExpandingBloodDecalPool.cs`: `24`-slot FIFO ring-buffer of URP `DecalProjector`s with wet glossy dark-crimson material (`Smoothness 0.90` to catch flashlight & muzzle strobe) that smoothly expand on floors and project exit splatters on walls (`Physics.RaycastNonAlloc`).
5. Implement `CoopGoreCrunchAudioController.cs`: 4-layer zero-GC KF2 crunch synthesis (Sub-Bass Thump + Dry Bone Crack + `+18ms` Wet Flesh Burst + delayed floor drops; procedural `AudioClip` synthesis in `Awake()` if repo clips are absent) + `Reduced Gore` accessibility parity.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset` Decal Renderer Feature enabled) · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `GoreAudioVfxDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`LateUpdate()`. Pre-warm ALL gibs, arterial emitters, `24` URP Decals, `RaycastHit[1]`, and `AudioSource`s in `Awake()`.
- **Performance Budget:** `<= 150` Draw Calls, `<= 1.5 GB` VRAM, `0` pink shaders.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-gore-03-arterial-fountain-blood-pools-kf2-crunch`.
2. Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).
3. Inspect `CoopOrganicDismembermentController.cs`, `CoopRegionalRagdollController.cs`, `PC_RPAsset.asset` (Decal Renderer Feature), and `CoopZombiesHud`.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
- **WP-01:** Implement `GoreAudioVfxDomain.cs` (arterial pressure curve, blood pool expansion curve, 4-layer crunch schedule, `< 3.5m` lens blood intensity).
- **WP-02:** Implement `CoopArterialSprayPool.cs` & `CoopBallisticGibPool.cs` (100% pre-warmed, stump-attached pressurized fountain, `8–10` spinning gibs with wet bounce SFX, clean recycle).
- **WP-03:** Implement `CoopExpandingBloodDecalPool.cs` (`24`-slot FIFO URP `DecalProjector` pool, glossy `#3A0303` wet blood material, wall exit raycast + expanding floor pools).
- **WP-04:** Implement `CoopGoreCrunchAudioController.cs` (4-layer staggered crunch synthesis, `0 B/frame` GC) + `25ms` local-only ViewModel micro-hitstop (**NEVER** `Time.timeScale`) + `< 3.5m` lens blood droplets.
- **WP-05:** Wire `Reduced Gore` toggle cleanly and ensure `#if LS_HAS_NGO` remote clients see arterial spray, gibs, and decals cleanly within `<= 80 KB/s` (keeping lens blood & micro-hitstop local-only).
- **WP-06:** Add `GoreAudioVfxDomainTests.cs` (`.NET 9`) and `CoopGoreVfxAudioPlayModeTests.cs` (`0 B/frame` GC, 25th FIFO decal wraparound, expanding pool radius bounds, `Reduced Gore` suppression) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B & Bucket C (MPPM 4P) marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```