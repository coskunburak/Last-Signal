---
doc_id: LS-PLAN-SCHAR04
sprint_id: S-CHAR-04
project: Project Last Signal
version: 4.0.0
date: 2026-12-13
language: en
phase: P03
days: 2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Quantized NGO 2.x Sync)"
target_gate: G3
traceability: [REQ-NET-001, REQ-PERF-001, REQ-PERF-003, ADR-001, D-002]
---

# `S-CHAR-04` — 4P Co-op Quantized Animation Sync, 3P Muzzle VFX & MPPM Stress Test

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Prerequisites:** `S-CHAR-03` signed off · `com.unity.netcode.gameobjects >= 2.0.0` & `com.unity.multiplayer.playmode` installed.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Synchronize 3P character animations, aim pitch, weapon slots, reload/melee/downed states, and 3P muzzle flashes across **1–4P Co-op** without the bandwidth/GC overhead of Unity's `NetworkAnimator`. Use a compact, deterministic, quantized Pure C# struct (`PlayerAnimNetState`, `<= 16 bytes`) replicated via `#if LS_HAS_NGO` with a smooth `100 ms` remote interpolation buffer, staying strictly within the `<= 80 KB/s` bandwidth and `0 B/frame` GC budgets.

### 2. Technical Architecture & File Ownership
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `PlayerAnimNetState.cs` | Create | `"noEngineReferences": true`, `"references": []`, fixed-size primitives (`sbyte`, `short`, `byte`, `ushort`) |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopPlayerAnimNetSync.cs`, `CoopThirdPersonVfxBridge.cs` | Implement / Wire | `#if LS_HAS_NGO` isolated; Solo `LocalLoopback` parity |
| **Verification (`LastSignal.CoopZombies.Tests`)** | `PlayerAnimNetStateTests.cs`, `SChar04_CoopAnimSyncPlayModeTests.cs` | Add / Execute | `.NET 9` Quantization + PlayMode + Bucket C MPPM 4P |

### 3. Authoritative C# Contract
```csharp
// Namespace: LastSignal.CoopZombies.Domain (Pure C#, noEngineReferences: true)
[Flags]
public enum PlayerAnimFlags : ushort
{
    None = 0, Sprinting = 1 << 0, Crouching = 1 << 1, Grounded = 1 << 2,
    Ads = 1 << 3, Downed = 1 << 4, Reviving = 1 << 5, Reloading = 1 << 6
}

public struct PlayerAnimNetState : IEquatable<PlayerAnimNetState>
{
    public sbyte MoveXQuantized;     // [-100..100] -> [-1.0..1.0]
    public sbyte MoveYQuantized;     // [-100..100] -> [-1.0..1.0]
    public short AimPitchCentideg;   // [-9000..9000] -> [-90.0..90.0 deg]
    public byte WeaponSlot;
    public byte ActionCounter;       // Monotonic counter for discrete Fire/Melee/Reload triggers
    public byte LastActionType;      // 0=None, 1=Fire, 2=Reload, 3=Melee
    public ushort Flags;             // PlayerAnimFlags
}
```

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — Pure C# `PlayerAnimNetState.cs` (`Domain`):** Implement quantized pack/unpack helpers (`CultureInfo.InvariantCulture`, clamping, `IEquatable<PlayerAnimNetState>`) in `LastSignal.CoopZombies.Domain` + `.NET 9` round-trip precision tests.
- **`WP-02` — NGO 2.x Replication (`CoopPlayerAnimNetSync.cs`):** Replicate `PlayerAnimNetState` behind `#if LS_HAS_NGO` (`NetworkVariable<PlayerAnimNetState>` with `INetworkSerializable` wrapper or 30Hz snapshot embedding, owner-write/host-validated, dirty-throttled) with zero `NetworkAnimator` usage and full Solo `LocalLoopback` fallback.
- **`WP-03` — Remote `100 ms` Interpolation & Discrete Action Triggers:** Smoothly damp `MoveX`, `MoveY`, and `AimPitch` on remote clients (`100 ms` interpolation buffer) so `120–150 ms` RTT + `2%` packet loss never causes animation jitter; fire `TriggerFire/Reload/Melee` cleanly on `ActionCounter` deltas.
- **`WP-04` — 3P Muzzle Flash & Weapon Swap Visual Sync (`CoopThirdPersonVfxBridge.cs`):** Trigger pooled 3P muzzle flash/tracer VFX from the remote player's 3P `MuzzlePivot` on Fire events, and swap the 3P world weapon mesh/IK sockets when `WeaponSlot` changes.
- **`WP-05` — Disconnect / Despawn Teardown Safety:** Cleanly reset `RigBuilder`, pooled VFX handles, and event subscriptions in `OnNetworkDespawn()` / `OnDisable()` with `0` leaked `NetworkObject`s.
- **`WP-06` — Automated Tests & Bucket C MPPM 4P Runbook:** Add `PlayerAnimNetStateTests.cs` & `SChar04_CoopAnimSyncPlayModeTests.cs` (`0 B/frame` GC) and document the exact Bucket C MPPM 4P (`120 ms` RTT, `2%` loss, `<= 80 KB/s`) verification checklist.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO CODING AGENT)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-CHAR-04)
You are a Principal Unity Multiplayer & Animation Systems Engineer executing **Sprint `S-CHAR-04` — 4P Co-op Quantized Animation Sync, 3P Muzzle VFX & MPPM Stress Test** for **Project Last Signal** (Phase `P03`, Target Gate `G3`).

Your mission is to synchronize 1–4P character animations, aim pitch, weapon swaps, and 3P muzzle flashes without `NetworkAnimator`:
1. Pure C# quantized `PlayerAnimNetState.cs` (`<= 16 bytes`) in `LastSignal.CoopZombies.Domain`.
2. `CoopPlayerAnimNetSync.cs` (`#if LS_HAS_NGO` with Solo `LocalLoopback` parity) replicating state cleanly within `<= 80 KB/s` bandwidth.
3. Smooth `100 ms` remote interpolation buffer resilient to `150 ms` RTT + `2%` packet loss, plus monotonic `ActionCounter` for discrete Fire/Reload/Melee triggers.
4. `CoopThirdPersonVfxBridge.cs` triggering pooled 3P muzzle flashes and 3P weapon swaps on remote teammates.
5. Zero leaked `NetworkObject`s on disconnect/despawn and `0 B/frame` steady-state GC.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Assembly Boundaries:** `PlayerAnimNetState.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate all NGO 2.x code behind `#if LS_HAS_NGO`. Do NOT use `NetworkAnimator`.
- **Performance & Network Budgets (`REQ-NET-001`, `REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()` / 30Hz ticks; `<= 80 KB/s` per-client bandwidth.
- **Determinism:** Use fixed-size primitives (`sbyte`, `short`, `byte`, `ushort`) and `CultureInfo.InvariantCulture`.
- **Teardown Safety:** Unsubscribe all events and release pooled VFX in `OnDisable()` / `OnNetworkDespawn()`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-char-04-4p-coop-anim-sync`.
2. Run Bucket A baseline audits and confirm `PASS`:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect `CoopThirdPersonRigController.cs`, `CoopCharacterVisibilityController.cs`, and existing `#if LS_HAS_NGO` network components.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Implement `PlayerAnimNetState.cs` in `LastSignal.CoopZombies.Domain` + `PlayerAnimNetStateTests.cs` in `Tools/CzDomainVerify/`.
- **WP-02:** Implement `CoopPlayerAnimNetSync.cs` (`#if LS_HAS_NGO` + Solo fallback) replicating quantized state without `NetworkAnimator`.
- **WP-03:** Implement `100 ms` remote interpolation smoothing and monotonic `ActionCounter` trigger dispatch.
- **WP-04:** Implement `CoopThirdPersonVfxBridge.cs` for pooled 3P muzzle flashes and 3P weapon slot visual swaps.
- **WP-05:** Verify clean `OnNetworkDespawn()` / `OnDisable()` teardown with `0` leaked `NetworkObject`s.
- **WP-06:** Add `SChar04_CoopAnimSyncPlayModeTests.cs` asserting `0 B/frame` GC and run all Bucket A audits post-implementation.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B & Bucket C (MPPM 4P `120 ms` RTT / `2%` loss) marked `OWNER_VERIFICATION_REQUIRED` with exact manual steps.
```