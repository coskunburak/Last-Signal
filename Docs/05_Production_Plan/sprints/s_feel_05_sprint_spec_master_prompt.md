---
doc_id: LS-PLAN-SFEEL05
sprint_id: S-FEEL-05
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1-2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Procedural Hit-Flinch & Layered Audio)"
target_gate: G3
traceability: [REQ-COMBAT-001, REQ-AI-001, REQ-AUDIO-001, REQ-PERF-003, ADR-012]
---

# `S-FEEL-05` — Locational Zombie Stopping Power (Hit-Flinch / Stumble) & Headshot Crunch Confirmation

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-FEEL-03` (`ZombieMeleeWindupDomain`), Zombie Hitbox / Damage Receiver, `CoopZombieEyeGlowController`.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Eliminate the "bullet sponge" sensation where zombies walk straight through gunfire without reacting:
1. **Locational Stopping Power (`LocationalHitReactionDomain.cs`):** Classify every bullet impact into `Head`, `Torso`, `LeftArm`, `RightArm`, or `Legs`. Accumulate a **Stagger Meter** per zombie scaled by weapon caliber (`M870 Pump` delivers massive stopping power; `M9 Tact-9mm` requires headshots or rapid bursts to stagger).
2. **Procedural Upper-Body / Bone Hit-Flinch (`CoopZombieHitReactionController.cs`):** Even on non-staggering hits, apply a crisp `0.14–0.22s` additive bone/spine snap away from the bullet vector (shoulder twists back, head snaps backward) so *every single round* visibly impacts the zombie's body.
3. **Leg-Shot Stumble & Heavy Stagger:** Hitting legs or filling the Stagger Meter triggers a `0.55–0.80s` stumble/flinch that briefly slows movement (`0.35x`) and **interrupts** an active `ZombieMeleeWindupState` (rewarding panic-shotgun blasts!).
4. **Dopamine Headshot Crunch & Kill Confirmation:**
   - **Audio:** Multi-layered headshot crunch (crisp skull crack + wet impact + subtle high-frequency kill-confirm chime on fatal headshots).
   - **HUD Hitmarker:** Zero-GC pooled center-crosshair hitmarker (crisp White ticks for body hits, enlarged Crimson X for headshots/kills, `0.12s` decay).
   - **Instant Eye Extinguish:** Fatal headshots immediately snap `CoopZombieEyeGlowController` to `0` emission on the exact impact frame.

---

### 2. Mathematical Model (`LocationalHitReactionDomain.cs`)
- **Stagger Accumulation:**
  $$S_{\text{next}} = S_{\text{curr}} + (\text{WeaponStaggerPower} \cdot M_{\text{zone}})$$
  - Zone Multipliers $M_{\text{zone}}$: `Head = 1.65`, `Legs = 1.35`, `Torso = 1.0`, `Arms = 0.75`.
  - Stagger decays smoothly at `25 / sec` when not taking fire.
  - When $S \ge S_{\text{threshold}}$ (`Standard = 55`, `Stalker = 40`, `Brute = 140`, `Crawler = 35`) and `staggerCooldown <= 0`: trigger `Stumble/Stagger` (`0.65s`) and set `staggerCooldown = 1.8s` (prevents infinite permastagger on Brutes).

---

### 3. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/LocationalHitReactionDomain.cs` (new)
- **Runtime:** `CoopZombieHitReactionController.cs` (new), `CoopHitmarkerHud.cs` (new), `CoopHitConfirmationAudio.cs` (new)
- **Tests:** `Tools/CzDomainVerify/LocationalHitReactionDomainTests.cs`, `CoopHitReactionPlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-05)
You are a Principal Unity Combat Feel, Animation & Audio Engineer executing **Sprint `S-FEEL-05` — Locational Zombie Stopping Power (Hit-Flinch / Stumble) & Headshot Crunch Confirmation** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Gate `G3`).

Your mission:
1. Implement Pure C# `LocationalHitReactionDomain.cs` (`LastSignal.CoopZombies.Domain`) classifying hit zones (`Head/Torso/LeftArm/RightArm/Legs`), computing stagger accumulation + cooldown anti-permastagger, and outputting directional bone flinch impulses.
2. Implement `CoopZombieHitReactionController.cs`: applies crisp `0.16s` procedural additive bone/upper-body flinch in `LateUpdate()` away from the bullet vector (zero Animator state-lock!), triggers `0.65s` stumble/slow on stagger threshold, and cancels active `ZombieMeleeWindupState` on stagger.
3. Implement `CoopHitmarkerHud.cs` (zero-GC HUD hitmarker: White body ticks, Crimson headshot/kill X, `0.12s` crisp fade) and `CoopHitConfirmationAudio.cs` (layered headshot crunch + fatal kill-confirm tick).
4. Ensure fatal headshots immediately extinguish `CoopZombieEyeGlowController`.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `LocationalHitReactionDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`LateUpdate()`. Cache spine/head bone transforms and `AudioSource`s in `Awake()`. Reset stagger/flinch cleanly on zombie object-pool recycle.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-feel-05-locational-stopping-power-headshot-crunch`.
2. Run Bucket A audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect zombie hitboxes, bullet raycast hit-zone detection, `ZombieMeleeWindupDomain`, and `CoopZombiesHud`.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
- **WP-01:** Implement `LocationalHitReactionDomain.cs` (hit zones, stagger meter + decay + anti-permastagger cooldown, directional flinch impulse).
- **WP-02:** Implement `CoopZombieHitReactionController.cs` (additive `LateUpdate()` spine/head bone flinch + stumble speed multiplier + `ZombieMeleeWindupState.CancelAndReset()` on stagger).
- **WP-03:** Implement `CoopHitmarkerHud.cs` (zero-GC White body / Crimson headshot-kill hitmarker in `CoopZombiesHud`).
- **WP-04:** Implement `CoopHitConfirmationAudio.cs` (layered headshot crunch + body thud + kill-confirm audio; procedural fallback clips if none exist).
- **WP-05:** Wire `#if LS_HAS_NGO` hit confirmation strictly to the shooting client (`IsOwner`) and pool reset on zombie respawn.
- **WP-06:** Add `LocationalHitReactionDomainTests.cs` (`.NET 9`) and `CoopHitReactionPlayModeTests.cs` (`0 B/frame` GC, stagger interrupt, pool reset) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```