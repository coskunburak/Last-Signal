---
doc_id: LS-PLAN-SFEEL06
sprint_id: S-FEEL-06
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1 Focused Engineering Day (~8 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Physics NonAlloc Cone Shove)"
target_gate: G3
traceability: [REQ-COMBAT-001, REQ-AI-001, REQ-PERF-003, ADR-001, ADR-012]
---

# `S-FEEL-06` — `[V]` Tactical Cone Shove, Melee Attack Interrupt & Tactile Hitstop

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-CHAR-02` (`[V]` Melee ViewModel animation), `S-FEEL-03` (`ZombieMeleeWindupDomain`), `S-FEEL-05` (`CoopZombieHitReactionController`).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Evolve `[V]` Melee from a basic single-target poke into a **Darktide / Left 4 Dead 2 Tactical Cone Shove** that rewards skill and creates breathing room in tight corridors:
1. **Cone Area-of-Effect Shove (`TacticalShoveDomain.cs`):** Pressing `[V]` sweeps a `2.45m` range, `±42°` forward cone (up to `5` zombies simultaneously via pre-allocated `Physics.OverlapSphereNonAlloc`).
2. **Physical Knockback & Stagger:** Pushes struck zombies `1.4–1.8m` backward along the shove vector and applies a `0.85s` stagger (`Brute` resists full knockback with a shorter `0.40s` flinch).
3. **Counterplay Attack Interrupt:** Shoving a zombie that is mid-`Windup` (`S-FEEL-03` telegraph snarl) **cancels its claw swipe cleanly**, plays a crisp heavy-interrupt thud, and grants a `30ms` local visual/ViewModel micro-hitstop + subtle camera punch so the player *feels* the weight of the weapon stock slamming into the attacker.
4. **Anti-Spam Cooldown (`0.75s`):** Prevents mindless shove-locking while keeping emergency crowd control responsive.

---

### 2. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalShoveDomain.cs` (new)
- **Runtime:** `CoopTacticalShoveController.cs` (new), existing `[V]` Melee input/action handler (wire cleanly)
- **Tests:** `Tools/CzDomainVerify/TacticalShoveDomainTests.cs`, `CoopTacticalShovePlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-06)
You are a Principal Unity Combat Feel & Systems Engineer executing **Sprint `S-FEEL-06` — `[V]` Tactical Cone Shove, Melee Attack Interrupt & Tactile Hitstop** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Gate `G3`).

Your mission:
1. Implement Pure C# `TacticalShoveDomain.cs` (`LastSignal.CoopZombies.Domain`) handling cone geometry (`range 2.45m`, `halfAngle 42°`), `0.75s` anti-spam cooldown, knockback impulse calculation, and windup-interrupt detection.
2. Implement `CoopTacticalShoveController.cs` using pre-allocated `Collider[12]` (`Physics.OverlapSphereNonAlloc`, `0 B/frame` GC) to push up to `5` zombies back `1.4–1.8m`, trigger `0.85s` stagger, and immediately call `ZombieMeleeWindupState.CancelAndReset()` on any mid-windup zombie.
3. Add a crisp `30ms` local-only ViewModel/camera micro-hitstop (NEVER pausing `Time.timeScale` or NGO network ticks!) + heavy stock-impact SFX when the shove connects or interrupts an attack.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `TacticalShoveDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC. Pre-allocate `Collider[]` buffer in `Awake()`.
- **Multiplayer Safety:** NEVER mutate `Time.timeScale` for hitstop; implement hitstop purely as a `0.030s` ViewModel spring/animation pause on the local owner.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-feel-06-tactical-cone-shove-interrupt`.
2. Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).
3. Inspect existing `[V]` melee trigger, `CoopProceduralViewModelAnimator`, `ZombieMeleeWindupDomain`, and zombie NavMesh/knockback movement.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-05`)
- **WP-01:** Implement `TacticalShoveDomain.cs` (cone dot check, cooldown, knockback vector, archetype resistance, interrupt flag).
- **WP-02:** Implement `CoopTacticalShoveController.cs` (`OverlapSphereNonAlloc`, multi-zombie knockback, windup interrupt, `#if LS_HAS_NGO` server authority).
- **WP-03:** Add local-only `30ms` ViewModel micro-hitstop + `HeadBobPivot` shove punch + layered impact/interrupt SFX.
- **WP-04:** Wire cleanly into existing `[V]` melee input and ensure HUD `[V] MELEE` cooldown bar reflects the `0.75s` shove cooldown cleanly.
- **WP-05:** Add `TacticalShoveDomainTests.cs` (`.NET 9`) and `CoopTacticalShovePlayModeTests.cs` (`0 B/frame` GC, cone angle filtering, windup interrupt) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-05` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```