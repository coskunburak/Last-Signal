---
doc_id: LS-PLAN-SGORE02
sprint_id: S-GORE-02
project: Project Last Signal
version: 4.0.0
date: 2026-12-15
language: en
phase: P03
days: 2 Focused Engineering Days (~12-14 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Regional Ragdoll Physics & AI State Transitions)"
target_gate: G3
traceability: [REQ-AI-001, REQ-COMBAT-001, REQ-NET-001, REQ-PERF-003, ADR-001, ADR-012]
---

# `S-GORE-02` — Regional Ragdoll Torque, Headless Blind-Stumble, Leg-Sever Crawler Transition & 4P Bitmask Sync

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-GORE-01` (`OrganicDismembermentDomain`, `DismembermentMask`, `CoopOrganicDismembermentController`), `S-CHAR-04` (`#if LS_HAS_NGO` quantized sync).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Make dismembered zombies react like **living, heavy physical bodies** instead of rigid animated puppets that play the same canned death clip:

1. **Regional Ragdoll Torque (`CoopRegionalRagdollController.cs`):**
   - On fatal hit, disable `Animator` and `NavMeshAgent`, enable cached ragdoll `Rigidbody`s + `CharacterJoint`s, and apply an exact **localized ballistic impulse (`AddForceAtPosition`)** to the **specific struck bone** (`Head`, `LeftUpperArm`, `Chest`, `LeftUpperLeg`, etc.).
   - Shooting a zombie in the left shoulder with an `M870 Pump` physically spins its torso counter-clockwise into the corridor wall; shooting a leg sweeps the foot out from under it.
   - **Auto-Sleep & Budget Control:** Ragdolls automatically settle/freeze (`isKinematic = true`) after `3.5s` (or when angular/linear velocity `< 0.08`) to keep physics CPU cost locked at `<= 1.5 ms`.
2. **KF2 Signature: Headless Blind-Stumble (`HeadlessStumbleDomain.cs`):**
   - When `HeadObliterated` occurs on a Standard/Stalker zombie (configurable `45%` deterministic chance on non-point-blank kills), instead of dropping instantly, the headless body enters a **`1.1–1.6s` Blind-Stumble state**: it lurches forward 1–2 erratic steps flailing blindly (dealing `0` melee damage, `ZombieMeleeWindupState` permanently cancelled) before collapsing into full ragdoll.
3. **Leg-Sever -> Live Crawler Transition:**
   - Severing `LeftLeg` or `RightLeg` while the zombie still has HP does NOT kill it—it immediately knocks the zombie down into the **Crawler** locomotion state (`0.40x` move speed, low capsule collider height `0.65m`, low ankle-swipe reach `1.85m`), forcing the player to aim down into the dark!
4. **4P Co-op `ushort` Bitmask Replication (`#if LS_HAS_NGO`):**
   - Replicate `DismembermentMask` (`ushort` = **2 bytes**) + quantized fatal impulse direction (`3 sbytes` = **3 bytes**) so all 4 co-op players see identical severed limbs, headless stumbles, crawlers, and ragdoll knockbacks within `<= 80 KB/s`.

---

### 2. Mathematical Model (`HeadlessStumbleDomain.cs`)
All deterministic stumble and ragdoll impulse scaling lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`):

- **Caliber Ragdoll Impulse ($J$ in $\text{N}\cdot\text{s}$):**
  - `M9 Tact-9mm`: $J_{\text{base}} = 14.0\text{ N}\cdot\text{s}$ (clean knockback without cartoonish moon-launches).
  - `M870 Pump`: $J_{\text{base}} = 38.0\text{ N}\cdot\text{s}$ at `< 5m`, decaying to `18.0` at `12m` (visceral close-range slam).
  - Hard velocity clamp: `MaxRagdollBoneSpeed = 9.5 m/s` (guarantees zero ragdoll spaghetti/stretching or wall-tunneling).
- **Headless Stumble Curve:**
  - Duration $T_s \in [1.10, 1.55]\text{ s}$. Forward speed decays quadratically $v(t) = v_{\text{walk}} \cdot 0.65 \cdot (1 - t / T_s)^2$ with lateral sway $\sin(7.5 t) \cdot 0.45\text{ m/s}$ until $t \ge T_s \implies \text{TriggerRagdollCollapse} = \text{true}$.

---

### 3. File Ownership & Contracts
- **Domain:** `Assets/LastSignal/Scripts/CoopZombies/Domain/HeadlessStumbleDomain.cs` (new)
- **Runtime:** `CoopRegionalRagdollController.cs` (new), `CoopZombieCrawlerTransition.cs` (new), `CoopDismembermentNetSync.cs` (new, `#if LS_HAS_NGO`)
- **Tests:** `Tools/CzDomainVerify/HeadlessStumbleDomainTests.cs`, `CoopRegionalRagdollPlayModeTests.cs`

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-GORE-02)
You are a Principal Unity Physics, Ragdoll, AI & Netcode Engineer executing **Sprint `S-GORE-02` — Regional Ragdoll Torque, Headless Blind-Stumble, Leg-Sever Crawler Transition & 4P Bitmask Sync** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, `CZ_Arena_AshCreek.unity`, Phase `P03`, Target Gate `G3`).

Your mission:
1. Implement Pure C# `HeadlessStumbleDomain.cs` (`LastSignal.CoopZombies.Domain`) managing headless blind-stumble duration/erratic velocity decay, leg-sever crawler state flags, and clamped caliber ragdoll impulse magnitudes (`<= 9.5 m/s` bone speed cap).
2. Implement `CoopRegionalRagdollController.cs`: caches all ragdoll `Rigidbody`s/`Collider`s in `Awake()`, activates ragdoll on death, applies localized `AddForceAtPosition` to the exact struck bone (shoulder spin, leg sweep, headshot snap), auto-sleeps ragdolls after `3.5s` for CPU budget, and restores kinematic animated pose cleanly on object-pool recycle.
3. Implement `CoopZombieCrawlerTransition.cs`: severing `LeftLeg` or `RightLeg` on a living zombie drops it into Crawler locomotion (`0.40x` speed, low capsule height `0.65m`); `HeadObliterated` triggers a `1.1–1.55s` erratic headless stumble (zero melee damage) before ragdoll collapse.
4. Implement `CoopDismembermentNetSync.cs` (`#if LS_HAS_NGO`): replicates `ushort DismembermentMask` (`2 bytes`) + quantized impulse direction (`3 sbytes`) within `<= 80 KB/s` with full Solo (`LocalLoopback`) parity.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** modify `Assets/ThirdParty/`.
- **Assembly Boundaries:** `HeadlessStumbleDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`FixedUpdate()`. Cache all `Rigidbody[]`, `Collider[]`, and initial local bone poses in `Awake()`.
- **Physics Stability:** Enable `RigidbodyInterpolation.Interpolate` and `CollisionDetectionMode.ContinuousSpeculative` on active ragdoll pelvis/chest; strictly clamp applied velocity `<= 9.5 m/s` so ragdolls never explode or tunnel through corridor walls.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-gore-02-regional-ragdoll-headless-stumble-crawler`.
2. Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).
3. Inspect `CoopOrganicDismembermentController.cs`, zombie `Animator` / `NavMeshAgent` / `CapsuleCollider`, and existing zombie pool recycle logic.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
- **WP-01:** Implement `HeadlessStumbleDomain.cs` (stumble timer/sway curve, crawler flag, clamped ragdoll impulse calculator).
- **WP-02:** Implement `CoopRegionalRagdollController.cs` (cached ragdoll bones, bone-specific `AddForceAtPosition`, `3.5s` auto-sleep freeze, 100% clean pose restoration on pool recycle).
- **WP-03:** Implement `CoopZombieCrawlerTransition.cs` (live leg-sever -> Crawler state + capsule resize; `HeadObliterated` -> blind-stumble -> ragdoll collapse; cancels `ZombieMeleeWindupState`).
- **WP-04:** Implement `CoopDismembermentNetSync.cs` (`#if LS_HAS_NGO` `ushort` bitmask + `3 sbytes` impulse sync, Solo parity, `<= 80 KB/s`).
- **WP-05:** Add `HeadlessStumbleDomainTests.cs` (`.NET 9`) and `CoopRegionalRagdollPlayModeTests.cs` (`0 B/frame` GC, ragdoll auto-sleep, pool recycle restores kinematic animator cleanly, crawler capsule height check).
- **WP-06:** Run all Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B & Bucket C (MPPM 4P) marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```