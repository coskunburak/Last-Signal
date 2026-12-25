---
doc_id: LS-PLAN-SFEEL03
sprint_id: S-FEEL-03
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1-2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Procedural/CC0 Audio & Impact-Frame Sync)"
target_gate: G3
traceability: [REQ-AI-001, REQ-AUDIO-001, REQ-NET-001, REQ-PERF-003, ADR-001, ADR-012]
---

# `S-FEEL-03` — Zombie Attack Telegraph, Impact-Frame Sync, Layered Spatial Audio & Low-Pass Ducking

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-FEEL-01` (`CoopPlayerDamageFeedbackBus`), `S-FEEL-02` (`CoopDamagePostProcessDriver`), `S-CHAR-04` (`#if LS_HAS_NGO` 4P sync).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Transform zombie melee from unfair instant-contact damage into **high-skill, readable survival-horror counterplay** with visceral audio feedback:
1. **Proximity Attack Telegraph (`0.25–0.35s` Window):** When a zombie enters melee wind-up (`2.0–2.5m`), it plays a sharp 3D spatialized **pre-attack snarl/inhale** `0.25–0.35s` *before* damage lands—giving attentive players a split-second window to hear a Stalker behind them and sidestep/strafe out of range.
2. **Impact-Frame Damage Synchronization:** Move zombie damage application out of generic trigger/overlap ticks and bind it strictly to the **attack wind-up apex (impact frame)** with a final distance + facing-cone validation (`<= meleeReach` at impact time). If the player dodged out of reach during the `0.30s` telegraph, the swipe cleanly whiffs!
3. **3-Layer Damage Audio System (`CoopDamageAudioController.cs`):**
   - **Layer 1 (Impact Material):** Crisp kevlar/vest thud when `ArmorDamage > 0`; visceral flesh/claw tear when `HealthDamage > 0`.
   - **Layer 2 (Player Vocal Effort):** Cooldown-gated breath-gasp / pain grunt scaled by damage severity and remaining HP.
   - **Layer 3 (Low-HP Heartbeat Loop):** Smoothly fades in a rhythmic low-end heartbeat loop when `HP <= 35%`, phase-synced with `S-FEEL-02`'s visual vignette pulse.
4. **Dynamic Audio Low-Pass Ducking (`CoopAudioDuckingDriver.cs`):** On heavy hits (`>= 25` damage) or `HP <= 30%`, momentarily sweeps an `AudioLowPassFilter` / `AudioMixer` cutoff (`22000 Hz -> 1400 Hz -> 22000 Hz` over `0.35s`) so the world briefly muffles under shock while the heartbeat and impact punch through.
5. **4P Co-op Parity (`#if LS_HAS_NGO`):** Host/Server validates zombie impact-frame hits authoritatively and replicates the telegraph/hit event cleanly within the `<= 80 KB/s` budget; Low-Pass Ducking and Heartbeat play **strictly on the damaged local owner**.

---

### 2. State Machine & Timing Contract (`ZombieMeleeWindupDomain.cs`)

All timing logic lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):

```
[Idle/Chase] --(dist <= TriggerRange)--> [Windup / Telegraph (0.28s - 0.35s)]
                                                |
                                   (t >= ImpactTimeSec)
                                                v
                                     [Impact Frame Check]
                                     - dist <= MeleeReach?
                                     - target alive?
                                     -> YES: Apply Damage + Emit DamageFeedbackEvent
                                     -> NO:  Clean Whiff (counterplay rewarded!)
                                                |
                                                v
                                     [Recovery (0.45s - 0.60s)] --> [Idle/Chase]
```

- **Archetype Tuning:**
  - `Standard / Walker`: Windup `0.32s`, Reach `2.15m`, Recovery `0.55s`.
  - `Stalker`: Windup `0.26s`, Reach `2.05m`, Recovery `0.42s` (fast, relies on sharp telegraph snarl).
  - `Brute`: Windup `0.42s`, Reach `2.50m`, Recovery `0.75s` (heavy windup, massive camera punch + ducking).
  - `Crawler`: Windup `0.30s`, Reach `1.85m`, Recovery `0.50s`.

---

### 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/ZombieMeleeWindupDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDamageAudioController.cs` | Create | Pooled/cached `AudioSource`s, `0 B/frame` GC |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioDuckingDriver.cs` | Create | Smooth `AudioMixer` / `AudioLowPassFilter` cutoff sweep |
| **Runtime** | Existing Zombie Attack / AI Controller | Extend | Drive attacks through `ZombieMeleeWindupDomain` + spatial telegraph SFX |
| **Tests** | `Tools/CzDomainVerify/ZombieMeleeWindupDomainTests.cs`, `CoopDamageAudioPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + PlayMode `0 B/frame` GC + Bucket C MPPM |

---

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — Pure C# `ZombieMeleeWindupDomain.cs`:** Implement deterministic `ZombieMeleeWindupState` (`Idle`, `Windup`, `Recovery`) with archetype windup/recovery durations, telegraph trigger flag, impact-frame trigger flag, and reach validation.
- **`WP-02` — Zombie Telegraph Snarl & Impact-Frame Damage Wiring:** Integrate `ZombieMeleeWindupDomain` into the zombie melee controller so:
  - Entering `Windup` plays a 3D spatialized pre-attack snarl (`minDistance 1.5m`, `maxDistance 14m`) and triggers the zombie attack animation.
  - Damage is applied ONLY on the exact `ImpactFrame` if the target is still within `MeleeReach` (rewarding dodge/strafe counterplay).
  - Interrupted cleanly if the zombie dies or is staggered mid-windup (no ghost hits after death!).
- **`WP-03` — 3-Layer Damage Audio (`CoopDamageAudioController.cs`):** Subscribe to `CoopPlayerDamageFeedbackBus` and play:
  - Layer 1: Armor impact vs. Flesh claw impact (zero-alloc `PlayOneShot` with subtle pitch randomization `0.93..1.07`).
  - Layer 2: Cooldown-gated (`0.60s`) player pain/gasp effort.
  - Layer 3: Continuous `HP <= 35%` heartbeat loop (smooth volume fade in/out, stops cleanly on heal/death/disable).
- **`WP-04` — Dynamic Low-Pass Audio Ducking (`CoopAudioDuckingDriver.cs`):** Smoothly duck ambient/SFX low-pass cutoff (`22000 Hz -> 1400 Hz -> 22000 Hz` over `0.35s`) on heavy hits (`>= 25` dmg) or sustained subtle muffle at `HP <= 25%`, restoring cleanly to `22000 Hz` on heal/respawn/disable.
- **`WP-05` — 4P Co-op Authority & Network Parity (`#if LS_HAS_NGO`):** Ensure Host/Server executes the authoritative impact-frame reach check, replicates the zombie attack telegraph cleanly, and triggers `CoopDamageAudioController` + `CoopAudioDuckingDriver` ONLY on the damaged local client (`<= 80 KB/s` preserved).
- **`WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A/C Verification:** Verify dodge/whiff counterplay, mid-windup zombie death cancellation (zero ghost hits), `0 B/frame` GC, audio ducking reset on `OnDisable()`, and Bucket C MPPM 4P runbook.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-03)
You are a Principal Unity AI, Combat Feel & Spatial Audio Engineer executing **Sprint `S-FEEL-03` — Zombie Attack Telegraph, Impact-Frame Sync, Layered Spatial Audio & Low-Pass Ducking** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Target Gate `G3`).

Your mission is to complete the 6-layer hit-feedback system by upgrading zombie melee counterplay and spatial audio:
1. Pure C# `ZombieMeleeWindupDomain.cs` (`LastSignal.CoopZombies.Domain`) managing `Windup/Telegraph -> ImpactFrame -> Recovery` timing per zombie archetype.
2. Spatialized pre-attack snarl (`0.26–0.42s` before impact) + **Impact-Frame Damage Sync** with final reach validation (allowing players to hear and dodge attacks, and cancelling ghost hits if the zombie dies mid-windup).
3. `CoopDamageAudioController.cs`: 3-layer zero-GC audio (Armor vs. Flesh impact, cooldown-gated player gasp, `HP <= 35%` heartbeat loop).
4. `CoopAudioDuckingDriver.cs`: Smooth `0.35s` Low-Pass Filter ducking (`22000 Hz -> 1400 Hz -> 22000 Hz`) on heavy hits / critical HP, strictly local-owner only.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** add custom scripts under `Assets/ThirdParty/`. If placeholder SFX clips are needed, use existing repo clips or lightweight procedural `AudioClip` generation in `Awake()`/`Editor` (zero runtime GC).
- **Assembly Boundaries:** `ZombieMeleeWindupDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Zero `UnityEngine.Input.` calls. Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()` / `FixedUpdate()`. Cache all `AudioSource` and `AudioMixer` / `AudioLowPassFilter` references in `Awake()`.
- **Network Budget (`REQ-NET-001`):** Preserve `<= 80 KB/s` per-client bandwidth; server-authoritative impact check under `#if LS_HAS_NGO`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-feel-03-telegraph-impact-audio`.
2. Run Bucket A baseline audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect existing zombie AI/melee attack script, `CoopPlayerDamageFeedbackBus.cs`, and existing audio manager / `AudioMixer` setup.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Implement `ZombieMeleeWindupDomain.cs` in `LastSignal.CoopZombies.Domain` with archetype windup/reach/recovery timings, telegraph event, impact-frame event, and cancel-on-death support.
- **WP-02:** Wire `ZombieMeleeWindupDomain` into the zombie melee controller: play 3D spatialized pre-attack snarl on windup start, apply damage ONLY on impact frame if target is within reach, and cancel cleanly on zombie death/pool recycle.
- **WP-03:** Implement `CoopDamageAudioController.cs` (Armor vs. Flesh impact, cooldown-gated vocal effort, `HP <= 35%` heartbeat loop) subscribed to `CoopPlayerDamageFeedbackBus`.
- **WP-04:** Implement `CoopAudioDuckingDriver.cs` driving smooth `AudioLowPassFilter` / `AudioMixer` cutoff ducking on heavy hits and critical HP, restoring cleanly to `22000 Hz` on heal/respawn/disable.
- **WP-05:** Verify `#if LS_HAS_NGO` 4P co-op authority (server validates impact-frame hit; ducking & heartbeat run strictly on damaged local owner).
- **WP-06:** Add `ZombieMeleeWindupDomainTests.cs` (`.NET 9` — dodge whiff, mid-windup death cancellation, archetype timings) and `CoopDamageAudioPlayModeTests.cs` (`0 B/frame` GC, ducking reset on disable) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B & Bucket C (MPPM 4P) marked `OWNER_VERIFICATION_REQUIRED` with exact verification steps.
```