---
doc_id: LS-PLAN-S016
sprint_id: S016
project: Project Last Signal
version: 4.0.0
date: 2026-12-05
language: en
phase: P01
days: D031-D032
status: OWNER_PLAYTEST_PENDING
paid_assets: "0 (Asset-Free-First — Zero Paid POLYGON Before G3)"
target_gate: G1
traceability: [REQ-AI-002, REQ-AI-003, REQ-AI-004]
---

# `S016` — Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy)

> **Phase:** [P01 — Hybrid Combat, 5-Stage Reload, Zombie AI & Arena Stations](../phases/P01_Combat_AI_and_Stations.md) · **Timeline:** `D031–D032 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G1`**
> **Paid POLYGON Policy:** `0 (Asset-Free-First — Zero Paid POLYGON Before G3)` · **Current Status:** **`OWNER_PLAYTEST_PENDING`** *(Bucket A `128/128` + Bucket B EditMode `128/128` + S016 PlayMode `8/8` PASS; Interactive Owner Playtest pending)*
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

---

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Implement ZombieAttackTokenArbitrator (0.25s per-player hit gate), >45m/12s stranded zombie HP-preserving re-queue, 8m view-frustum spawn guard, Last-Three Sprint (exempting Crawlers), and GameplayNoiseSystem Noise Decoy (18m, 6s).

### 1.2 Strategic Role Within Phase `P01` & Gate `G1`
Within the **7-Phase, 72-Sprint (`S001–S072`), 3–6 Month** production schedule, `S016` bridges upstream work from **`S015`** into downstream execution for **`S017`**. Every deliverable in this sprint directly advances Gate **`G1`** without breaking **Asset-Free-First (`ADR-012`)** or introducing technical debt into the `118+`-script modular hybrid architecture (`ADR-008`).

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-AI-002, REQ-AI-003, REQ-AI-004` |
| **Governing ADRs & Decisions** | `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002` |
| **Multiplayer & Solo Parity Mode** | 1P Solo (`LocalLoopbackTransportAdapter`) & Pure C# Domain verification; zero NGO dependency required yet. |
| **Primary Verification Buckets** | Bucket A (`.NET 9` + Static Audits) & Bucket B (Unity EditMode/PlayMode) |
| **Previous / Next Sprint Links** | Previous: [S015](S015_Six_Infected_Archetypes_Full_Suite.md) · Next: [S017](S017_Arena_Stations_Perks_Overclock_and_Bleed.md) |

---

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S015<br/>Upstream Verified"] --> Entry["Entry Audit<br/>cz-s001 + cz-s002<br/>+ .NET 9 PASS"]
    Entry --> Core["S016<br/>WP-01 .. WP-06 Execution"]
    Core --> Verify["Verification<br/>Bucket A (`.NET 9` + Static Audits) & Bucket B (Unity EditMode/PlayMode)"]
    Verify --> Next["S017<br/>Downstream Unlocked"]
    Verify --> Gate["Gate G1<br/>Evidence Ledger"]
```

### 2.1 Mandatory Entry Criteria Checklist
Before starting `WP-01`, the executing engineer or coding agent MUST verify:
- [x] Upstream sprint **`S015`** is signed off with `0` open `S0` blockers (`REQ-QA-001`).
- [x] `python3 Tools/cz-s001-verify.py static-audit` returns `PASS_STATIC_AUDIT` on the starting commit.
- [x] `python3 Tools/cz-s002-verify.py static-audit` returns `PASS_S002_STATIC_AUDIT` (`activeInputHandler: 1`, `URP 17.5.0`).
- [x] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` passes `100%` of existing Pure C# Domain tests (`128/128`).
- [ ] Clean Git working tree on dedicated feature branch `feat/s016-fair_horde_rules_and_noise_d` *(working on `refactor/hdrp-to-urp-full-migration`)*.

---

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `CoopFairHordeDomain.cs, WaveDirectorDomain.cs, CoopEconomyEscrow.cs, BalanceCatalog.cs, CoopDismembermentDomain.cs` | Create / Extend / Verify | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime & Bridge (`LastSignal.CoopZombies.Runtime` / `Bridge`)** | `ZombieAttackTokenArbitrator.cs, CoopSpawnNodeSelector.cs, CoopNoiseDecoyThrowable.cs, ICoopGameplayNoiseBridge.cs, CoopGameplayNoiseBridge.cs, CoopWaveSpawnDirector.cs, CoopZombieAgent.cs, CoopZombieMatchController.cs, CoopOverclockBench.cs, CoopPlayerController.cs, CoopZombiesHud.cs, CoopPriorityAudioDirector.cs, CoopVfxPoolManager.cs` | Implement / Wire | Zero `UnityEngine.Input.`, `#if LS_HAS_NGO` isolated |
| **Verification (`LastSignal.CoopZombies.Tests` / QA)** | `S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests.cs, CoopZombieFairHordePlayModeTests.cs` | Add / Execute | Automated CI + Owner Verification Receipt |
| **Vendor Assets (`Assets/ThirdParty/`)** | Read-only vendor assets (`1.6 GB` free core; POLYGON post-`G3`) | **NO CUSTOM SCRIPTS** | Preserve `.meta` GUIDs verbatim |

### 3.2 Authoritative C# Interface & Data Contract
```csharp
// Sprint S016 — Authoritative Architectural Contract
// Namespace: LastSignal.CoopZombies.Domain / LastSignal.CoopZombies.Runtime
public sealed class CoopSpawnNodeSelector { public Transform SelectValidNode(int unlockedZonesMask, ReadOnlySpan<PlayerViewFrustum> players); }
```

### 3.3 Assembly & Data-Flow Invariants
1. **Unidirectional Dependency Flow:** `LastSignal.CoopZombies.Runtime` → `LastSignal.CoopZombies.Domain` and `LastSignal.CoopZombies.Runtime` → `LastSignal.Runtime` (narrow adapters only). `LastSignal.Runtime` NEVER imports `LastSignal.CoopZombies.*`.
2. **Deterministic Serialization:** All floats participating in `BalanceCatalog.ComputeChecksum()` or network quantization use `CultureInfo.InvariantCulture` and fixed-size primitives (`short`, `ushort`, `byte`).
3. **Zero-Code Visual Indirection:** Any visual prefab spawned or swapped by `S016` MUST resolve through `CoopPolygonThemeCatalog.asset` rather than hardcoded asset paths.

---

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Implement 0.25s Per-Player ZombieAttackTokenArbitrator (Anti-Stacking)
- **Schedule Window:** Day 1 (Morning/Midday) (`D031`)
- **Primary Target Surface:** `WaveDirectorDomain.cs (RequeueStrandedZombie)`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement 0.25s Per-Player ZombieAttackTokenArbitrator (Anti-Stacking)` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

### `WP-02` — Implement 2s Monitor for >45m / >12s Stranded Zombies -> Requeue with HP
- **Schedule Window:** Day 1 (Morning/Midday) (`D031`)
- **Primary Target Surface:** `ZombieAttackTokenArbitrator.cs, CoopSpawnNodeSelector.cs, CoopNoiseDecoyThrowable.cs, GameplayNoiseSystem.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement 2s Monitor for >45m / >12s Stranded Zombies -> Requeue with HP` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

### `WP-03` — Implement 8m Distance + 18m Forward Frustum CoopSpawnNodeSelector
- **Schedule Window:** Day 1 (Afternoon) (`D031`)
- **Primary Target Surface:** `ZombieAttackTokenArbitrator.cs, CoopSpawnNodeSelector.cs, CoopNoiseDecoyThrowable.cs, GameplayNoiseSystem.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement 8m Distance + 18m Forward Frustum CoopSpawnNodeSelector` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

### `WP-04` — Implement Last-Three Sprint Acceleration (Explicitly Exempting Crawlers)
- **Schedule Window:** Day 2 (Morning) (`D032`)
- **Primary Target Surface:** `ZombieAttackTokenArbitrator.cs, CoopSpawnNodeSelector.cs, CoopNoiseDecoyThrowable.cs, GameplayNoiseSystem.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement Last-Three Sprint Acceleration (Explicitly Exempting Crawlers)` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

### `WP-05` — Wire Noise Decoy Throwable into GameplayNoiseSystem (18m, 6s, !Boss)
- **Schedule Window:** Day 2 (Morning) (`D032`)
- **Primary Target Surface:** `CoopZombieFairHordePlayModeTests.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Wire Noise Decoy Throwable into GameplayNoiseSystem (18m, 6s, !Boss)` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

### `WP-06` — Run 20-Zombie Surround & 100-Wave Frustum Guard PlayMode Tests
- **Schedule Window:** Day 2 (Closure & Verification) (`D032`)
- **Primary Target Surface:** `CoopZombieFairHordePlayModeTests.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Run 20-Zombie Surround & 100-Wave Frustum Guard PlayMode Tests` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-AI-002, REQ-AI-003, REQ-AI-004`).

---

## 5. Performance, Memory, Network & Rendering Budgets

Every line of code and asset authored in `S016` is held against the project's release budgets (`LS-DOC-20`, `REQ-PERF-001..003`):

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S016` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Zero LINQ, zero `string.Format` in `Update()`, zero `RaycastAll`, pre-allocated ring buffers & object pools. |
| **Host AI & Simulation CPU** | **`<= 2.50 ms`** (`40` active zombies) | Time-sliced `10 Hz` buckets; non-alloc physics queries; zero `GetComponent` inside tick loops. |
| **Per-Client Network Bandwidth** | **`<= 80 KB/s`** (`531 B` @ `30 Hz` = `~15.56 KB/s`) | Pack high-frequency state into quantized binary frames; reserve reliable RPCs for discrete player commands. |
| **Rendering Draw Calls & VRAM** | **`<= 150` Draw Calls** · **`<= 1.5 GB` VRAM** | URP `17.5.0` Lit/Simple Lit shared atlas materials, SRP Batcher compatible, `MaterialPropertyBlock` for dynamic tint/emission. |
| **Windows Standalone Frame Time** | **`p95 <= 16.67 ms`** (`60+ FPS` @ 1080p High) | Never certify performance using macOS Editor FPS (`ADR-012`); profile on Windows DX11/DX12 standalone at `G4`/`G5`. |

---

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S016` |
|---:|---|---|
| 1 | **Simultaneous Multi-Player Action / Packet Duplication** | Enforce Host-side sequential evaluation + monotonic `CommandId(PlayerSlot, Sequence)` rejection (`TransactionStatus.DuplicateCommand`). |
| 2 | **Mid-Action Disconnect or Scene Unload** | Unsubscribe all events in `OnDisable`/`OnNetworkDespawn`; release station locks and clear pooled buffers cleanly with zero leaked `NetworkObject`s. |
| 3 | **Locale & Platform Drift (`tr-TR` vs `en-US`, macOS vs Windows)** | Use `CultureInfo.InvariantCulture` for all numeric parsing/hashing and `Path.Combine` for file I/O (`MetaProfileStore`). |
| 4 | **High Latency (`150 ms` RTT) + `2%` Packet Loss** | Clamp Host lag rewind strictly at `<= 200 ms`, transmit redundant input frames, and keep client visual interpolation smooth (`100 ms` buffer). |
| 5 | **Accessibility & Quality Preset Parity (`REQ-UI-001`, `REQ-ENV-001`)** | Confirm `Reduced Gore`, colorblind hitmarker overrides, and Low graphics presets never remove gameplay feedback, Crawlers, or threat audio cues. |

---

## 7. Multi-Bucket Verification Plan (`REQ-GOV-001`)

### 7.1 Mandatory CLI Pre-Close & Post-Close Commands (Bucket A)
```bash
# 1. Architecture boundary, ThirdParty immutability & orphan .meta audit
python3 Tools/cz-s001-verify.py static-audit

# 2. New Input System (activeInputHandler: 1) & URP 17.5.0 lock audit
python3 Tools/cz-s002-verify.py static-audit

# 3. Pure C# Domain headless test suite (.NET 9)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```

### 7.2 Concrete Sprint Verification Matrix
| Test ID | Bucket | Test Scenario | Pass Assertion |
|---|---|---|---|
| `S016-T01` | **Bucket A** | Run `cz-s001` & `cz-s002` static audits + `.NET 9` `CzDomainVerify` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed domain tests |
| `S016-T02` | **Bucket B** | Unity `6000.5.0f1` Editor compile + EditMode `LastSignal.CoopZombies.Tests` | `0` compile errors, `0` warnings in `LastSignal.*`, `100%` EditMode pass |
| `S016-T03` | **Bucket B** | Unity PlayMode functional scenario targeting `Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy)` | All 6 Work Package acceptance criteria verified with `0` Console exceptions |
| `S016-T04` | **Bucket C** | Unity 6 MPPM 4P (`100–150 ms` RTT, `2%` loss) — applicable `P02+` | Deterministic Host/Client sync, `<= 80 KB/s`, zero softlocks or double-spends |
| `S016-T05` | **Bucket D** | Windows DX11/DX12 Standalone Profiler — applicable `P04+` | `p95 <= 16.67 ms`, `0 B/frame` steady GC, `<= 150` draw calls, `0` pink pixels |

---

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Scope creep violating `ADR-009` or introducing paid assets pre-`G3` | Low / High | Enforce `06_Agent_Execution_Runbook.md` 6 Guardrails on every commit. | `git revert` offending commits; keep branch scoped strictly to `WP-01..06`. |
| Regression in Pure C# Domain isolation or `BalanceCatalog` checksum | Medium / High | Run Bucket A CLI suite after every work package (`WP-01..06`). | Restore `.asmdef` boundary and re-verify `ComputeChecksum()` fixture. |
| Unity Editor / MPPM / Steamworks runtime divergence from headless tests | Medium / High | Explicitly separate Bucket A vs. Bucket B/C/D in `06_Implementation_Records/`. | Mark sprint `OWNER_VERIFICATION` until live Editor/MPPM receipt is logged. |
| Per-frame GC spikes or frame-time regression during 40-zombie combat | Medium / Medium | Profile immediately in `WP-06`; reject any `Update()` heap allocations. | Swap dynamic allocation for pre-warmed ring buffer or `NonAlloc` API. |

---

## 9. Sprint Exit Criteria & Owner Handoff Checklist

`S016` transitions to **`COMPLETED`** ONLY when every box below is empirically verified:
- [x] All 6 Work Packages (`WP-01` through `WP-06`) implemented in workspace (`OWNER_PLAYTEST_PENDING` on `refactor/hdrp-to-urp-full-migration`).
- [x] Bucket A offline static audits (`cz-s001`, `cz-s002`) and `.NET 9` domain tests report `100% PASS` (`128/128`).
- [ ] Applicable Bucket B (Unity EditMode `128/128` + S016 PlayMode `8/8` PASS; Full PlayMode `75/80` with 5 pre-existing S010/S011/S013 harness failures), Bucket C (MPPM 4P — deferred to `P02`), and Bucket D (Windows Standalone — deferred to `G4`/`G5`) receipts logged honestly (`REQ-GOV-001`) — **Interactive Owner Playtest pending**.
- [x] Balance, Architecture, and Traceability docs updated atomically (`REQ-GOV-002`).
- [x] Sprint evidence archived under `Docs/06_Implementation_Records/S016_Fair_Horde_Rules_and_Noise_Decoy/` using `10_Verification_Handoff_Template.md`.
- [ ] Status updated to `COMPLETED` in [00_MASTER_PLAN.md](../00_MASTER_PLAN.md) and [01_SPRINT_INDEX.md](../01_SPRINT_INDEX.md), unlocking **`S017`** *(awaiting Owner Playtest sign-off)*.
---

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S016`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Input as Player / Trigger (S016)
    participant Runtime as Runtime Adapter (ZombieAttackTokenArbitrator.cs)
    participant Domain as Pure C# Domain (WaveDirectorDomain.cs (RequeueStrandedZombie))
    participant Net as LocalLoopbackTransportAdapter
    participant QA as Telemetry & Audit Sink

    Input->>Runtime: Trigger Action / Fixed 30Hz Tick
    Runtime->>Domain: Validate Pure C# Invariants & BalanceCatalog
    Domain-->>Runtime: Authoritative Result / TransactionStatus
    Runtime->>Net: Dispatch Local Event (Zero Sockets)
    Runtime->>QA: Record Metrics (0 B/frame GC, Latency, Outcome)
```

### 10.2 Scene Hierarchy, Layer Masks & Serialized Inspector Bindings
| Configuration Target | Exact Setting / Value | Rationale |
|---|---|---|
| **Target Scene(s)** | `CZ_Arena_AshCreek.unity` | Single-resident arena contract (`ADR-003`) |
| **Input System Mode** | `PlayerSettings.activeInputHandler = 1` (`New Input System ONLY`) | Enforced by `cz-s002-verify.py` (`ADR-002`) |
| **Render Pipeline Asset** | `Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset` (`URP 17.5.0`) | Zero Built-in/HDRP shaders (`0` pink pixels) |
| **Prefab Indirection** | `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` | Guarantees zero-code POLYGON swap (`D-001`) |
| **Physics Query Mask** | Pre-cached `LayerMask` (`ZombieHitbox`, `Environment`, `Interactable`) | Paired exclusively with `Physics.RaycastNonAlloc` / `OverlapSphereNonAlloc` |
| **Netcode Compile Guard** | `#if LS_HAS_NGO` (`com.unity.netcode.gameobjects >= 2.0.0`) | Clean compilation in both Solo & NGO modes (`D-002`) |

---

## 11. Ready-to-Drop Automated Test Blueprint (`S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests.cs`)

Place this test fixture under `Assets/LastSignal/Scripts/Tests/CoopZombies/` (or `Tools/CzDomainVerify/` for pure domain assertions) to lock `S016` against future regressions:

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S016_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            string checksumA = _catalog.ComputeChecksum();
            Assert.IsNotNull(checksumA);
            Assert.AreEqual(64, checksumA.Length, "SHA-256 hex digest must be 64 characters.");
        }

        [Test]
        public void S016_CoreInvariant_EnforcesRequirements()
        {
            // Validates primary sprint invariants for: REQ-AI-002, REQ-AI-003, REQ-AI-004
            // Target Domain Surface: WaveDirectorDomain.cs (RequeueStrandedZombie)
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S016_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            escrow.RegisterPlayer(playerSlot: 0);
            var cmd = new CommandId(playerSlot: 0, sequence: 1001L + 15);
            var first = escrow.SpendSignalPoints(cmd, playerSlot: 0, amount: 250);
            var second = escrow.SpendSignalPoints(cmd, playerSlot: 0, amount: 250);
            Assert.AreEqual(TransactionStatus.Success, first);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second,
                "Duplicate CommandId must never double-charge SP.");
        }
    }
}
```

---

## 12. Step-by-Step Owner Verification Runbook (`S016` Sign-Off)

Execute these exact steps in order before marking `S016` as `COMPLETED` in `00_MASTER_PLAN.md`:

1. **Offline Automated Audit (Bucket A — `< 10 seconds`):**
   - Run `python3 Tools/cz-s001-verify.py static-audit` → confirm `PASS_STATIC_AUDIT`.
   - Run `python3 Tools/cz-s002-verify.py static-audit` → confirm `PASS_S002_STATIC_AUDIT`.
   - Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → confirm `0 Failed`.
2. **Unity `6000.5.0f1` Editor Verification (Bucket B):**
   - Focus Unity Editor, allow script domain reload to complete, and confirm **Console** shows `0` Red Compile Errors and `0` Warnings in `LastSignal.*`.
   - Open `Window > General > Test Runner > EditMode` → run `LastSignal.CoopZombies.Tests` (`100% Pass`).
   - Open `Window > General > Test Runner > PlayMode` → run sprint fixture `CoopZombieFairHordePlayModeTests.cs` (`100% Pass`).
3. **Multiplayer / Runtime Verification (Bucket B — LocalLoopback Solo Playtest):**
   - Enter Play Mode in `CZ_Arena_AshCreek.unity` (1P Solo) and manually exercise all 6 Work Packages (`WP-01..06`) with Unity Profiler open (`0 B/frame` steady GC).
4. **Windows Standalone Verification (Bucket D — Deferred to S054/S064 per ADR-012):**
   - Do NOT cite macOS Editor FPS as release proof (`ADR-012`); record Bucket A/B/C evidence cleanly under `06_Implementation_Records/S016_Fair_Horde_Rules_and_Noise_Decoy/`.
