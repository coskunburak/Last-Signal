---
doc_id: LS-PLAN-SCHAR02
sprint_id: S-CHAR-02
project: Project Last Signal
version: 4.0.0
date: 2026-12-13
language: en
phase: P03
days: 2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Pure C# Spring Physics + Procedural IK)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-GUN-001, REQ-PERF-003, ADR-002, ADR-008]
---

# `S-CHAR-02` — Procedural FPS Motion, Gunplay Recoil, ADS & 5-Stage Reload Animation

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Prerequisites:** `S-CHAR-01` signed off with `0` open `S0` blockers.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Bring the 1P ViewModel to AAA game-feel by implementing a **Pure C# deterministic critical-damped spring solver** (`SpringDamperDomain`) driving layered procedural FPS motion: **Idle breathing**, **Walk figure-8 bob**, **Tactical Sprint tilt**, **Jump/Land weight dip**, **Mouse Look Sway**, **ADS alignment** (`AdsPivot`), **Recoil kick**, **Melee (`[V]`) swing**, and **5-Stage Reload (`READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER`)** synchronized with the HUD reload bar.

### 2. Technical Architecture & File Ownership
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `SpringDamperSolver.cs` | Create | `"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `ViewModelMotionProfile.cs` (ScriptableObject), `CoopViewModelProceduralAnimator.cs`, `CoopViewModelReloadDriver.cs` | Implement / Wire | Zero `UnityEngine.Input.` (read New Input System actions via existing input adapter), `#if LS_HAS_NGO` isolated |
| **Verification (`LastSignal.CoopZombies.Tests`)** | `SpringDamperDomainTests.cs`, `SChar02_ProceduralMotionPlayModeTests.cs` | Add / Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

### 3. Authoritative C# Contract
```csharp
// Namespace: LastSignal.CoopZombies.Domain (Pure C#, noEngineReferences: true)
public struct SpringDamperFloat
{
    public float Value;
    public float Velocity;
    public void Step(float target, float stiffness, float damping, float dt);
    public void AddImpulse(float impulse);
}

// Namespace: LastSignal.CoopZombies.Runtime
public sealed class CoopViewModelProceduralAnimator : MonoBehaviour
{
    public void ApplyProfile(ViewModelMotionProfile profile);
    public void TriggerRecoilImpulse(in Vector3 posKick, in Vector3 rotKick);
    public void TriggerMeleeSwing();
    public void SetReloadStage(int stageIndex, float normalizedProgress);
}
```

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — Pure C# `SpringDamperSolver.cs` (`Domain`):** Implement deterministic `SpringDamperFloat` and `SpringDamper3D` structs (no heap allocations, NaN/Inf clamping, fixed-step stability) in `LastSignal.CoopZombies.Domain` + `.NET 9` unit tests.
- **`WP-02` — Locomotion Procedural Layers (Idle, Walk, Sprint, Jump/Land):** Drive ViewModel root offset/rotation from player velocity and grounded state: subtle Idle breathing sine, Walk figure-8 bob, Tactical Sprint angled lower-hold, and Jump/Land vertical spring dip.
- **`WP-03` — Mouse Look Sway & Recoil Kick:** Feed New Input System Look delta into rotational/positional sway springs; wire weapon fire events to `TriggerRecoilImpulse()` with snappy kick and smooth recovery. Respect **Accessibility Reduced Camera Shake** toggle (`S038`).
- **`WP-04` — ADS (`AdsPivot`) Alignment & Sway Damping:** Smoothly interpolate weapon `AdsPivot` to camera center when aiming; automatically attenuate bob/sway amplitude (`~15–20%` of hipfire) for crisp sight picture.
- **`WP-05` — 5-Stage Reload & `[V]` Melee Procedural IK Driver:** Implement `CoopViewModelReloadDriver.cs` synced to the existing 5-stage reload state machine (`READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER`): detaches Left Hand IK from `LeftHandGrip` to `MagazinePivot`, lowers/inserts mag, racks slide/chamber, and returns to grip. Wire `[V]` Melee swipe impulse.
- **`WP-06` — `ViewModelMotionProfile` Assets & Zero-Alloc Tests:** Author per-archetype `ViewModelMotionProfile` ScriptableObjects (Pistol agile vs. Rifle/Shotgun heavier) and `SChar02_ProceduralMotionPlayModeTests.cs` asserting `0 B/frame` GC across all states.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO CODING AGENT)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-CHAR-02)
You are a Principal Unity Gameplay & Animation Systems Engineer executing **Sprint `S-CHAR-02` — Procedural FPS Motion, Gunplay Recoil, ADS & 5-Stage Reload Animation** for **Project Last Signal** (Phase `P03`, Target Gate `G3`).

Your mission is to drive the 1P ViewModel (from `S-CHAR-01`) with AAA procedural motion:
1. Pure C# deterministic `SpringDamperSolver.cs` (`LastSignal.CoopZombies.Domain`).
2. Layered locomotion motion: Idle breathing, Walk figure-8 bob, Tactical Sprint tilt, Jump/Land weight dip.
3. Mouse Look Sway, Weapon Recoil impulse, and ADS (`AdsPivot`) center alignment with automatic sway attenuation.
4. 5-Stage Reload (`READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER`) Left-Hand IK choreography + `[V]` Melee swing synced with the HUD reload bar.
5. Per-weapon `ViewModelMotionProfile` ScriptableObject (Pistol vs. Rifle/Shotgun weight).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Assembly Boundaries:** `SpringDamperSolver.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Zero `UnityEngine.Input.` calls anywhere.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()`. Zero LINQ, zero `string.Format`, zero `GetComponent` in tick loops.
- **Accessibility Parity (`REQ-UI-001`):** Respect `Reduced Camera Shake` / reduced motion settings without breaking ADS or reload clarity.
- **Teardown Safety:** Unsubscribe all weapon fire, reload, melee, and ADS events in `OnDisable()` / `OnNetworkDespawn()`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-char-02-procedural-fps-motion`.
2. Run Bucket A baseline audits and confirm `PASS`:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect `CoopViewModelRigController.cs`, `WeaponSocketAuthoring.cs`, and the existing 5-stage reload & weapon firing events.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Implement `SpringDamperSolver.cs` (`SpringDamperFloat`, `SpringDamper3D`) in `LastSignal.CoopZombies.Domain` + `SpringDamperDomainTests.cs` in `Tools/CzDomainVerify/`.
- **WP-02:** Implement `CoopViewModelProceduralAnimator.cs` locomotion layers (Idle, Walk, Sprint, Jump/Land).
- **WP-03:** Add Mouse Look Sway and `TriggerRecoilImpulse()` hooked into weapon fire events (respecting Reduced Shake).
- **WP-04:** Implement smooth ADS (`AdsPivot`) alignment with bob/sway attenuation.
- **WP-05:** Implement `CoopViewModelReloadDriver.cs` driving Left-Hand IK through all 5 reload stages (`LOCK`, `MAG OUT`, `MAG IN`, `CHAMBER`) and `[V]` Melee swing.
- **WP-06:** Create `ViewModelMotionProfile.cs` + Pistol/Rifle profile assets, add `SChar02_ProceduralMotionPlayModeTests.cs` asserting `0 B/frame` GC, and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if live Unity Editor is unavailable.
```