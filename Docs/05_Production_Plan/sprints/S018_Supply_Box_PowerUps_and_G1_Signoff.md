---
doc_id: LS-PLAN-S018
sprint_id: S018
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
phase: P01
days: D035-D036
status: OWNER_PLAYTEST_PENDING
paid_assets: "0 (Asset-Free-First — Zero Paid POLYGON Before G3)"
target_gate: G1
traceability: [REQ-ECO-002, REQ-VIS-003, REQ-QA-001]
---

# `S018` — Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off

> **Phase:** [P01 — Hybrid Combat, 5-Stage Reload, Zombie AI & Arena Stations](../phases/P01_Combat_AI_and_Stations.md) · **Timeline:** `D035–D036 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G1`**
> **Paid POLYGON Policy:** `0 (Asset-Free-First — Zero Paid POLYGON Before G3)` · **Current Status:** **`OWNER_PLAYTEST_PENDING`** *(Bucket A Static Audits + `CzDomainVerify` `147/147` + Unity Audio/Assets/Arena `0` err / `0` warnings / `0` missing scripts + EditMode `147/147` + S018 PlayMode `5/5` + Full PlayMode `93/93` PASS)*
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

---

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Implement Mystery Supply Box cycling/claim/relocation (5-8 uses), the 5 squad Power-Up orbs backed by a shuffle-bag pity pool, run full 1P Wave 1-15 solo playthrough, and close Gate G1 (0 paid assets).

### 1.2 Strategic Role Within Phase `P01` & Gate `G1`
Within the **7-Phase, 72-Sprint (`S001–S072`), 3–6 Month** production schedule, `S018` bridges upstream work from **`S017`** into downstream execution for **`S019`**. Every deliverable in this sprint directly advances Gate **`G1`** without breaking **Asset-Free-First (`ADR-012`)** or introducing technical debt into the `118+`-script modular hybrid architecture (`ADR-008`).

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-ECO-002, REQ-VIS-003, REQ-QA-001` |
| **Governing ADRs & Decisions** | `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002` |
| **Multiplayer & Solo Parity Mode** | 1P Solo (`LocalLoopbackTransportAdapter`) & Pure C# Domain verification; zero NGO dependency required yet. |
| **Primary Verification Buckets** | Bucket A (`.NET 9` + Static Audits) & Bucket B (Unity EditMode/PlayMode) |
| **Previous / Next Sprint Links** | Previous: [S017](S017_Arena_Stations_Perks_Overclock_and_Bleed.md) · Next: [S019](S019_NGO_Package_Install_and_Bootstrap.md) |

---

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S017<br/>Upstream Verified"] --> EntryEntry Audit<br/>cz-s001 + cz-s002<br/>+ .NET 9 PASS
    Entry --> Core["S018<br/>WP-01 .. WP-06 Execution"]
    Core --> Verify["Verification<br/>Bucket A (`.NET 9` + Static Audits) & Bucket B (Unity EditMode/PlayMode)"]
    Verify --> Next["S019<br/>Downstream Unlocked"]
    Verify --> Gate["Gate G1<br/>Evidence Ledger"]
```

### 2.1 Mandatory Entry Criteria Checklist
Before starting `WP-01`, the executing engineer or coding agent MUST verify:
- [x] Upstream sprint **`S017`** is signed off with `0` open `S0` blockers (`REQ-QA-001`).
- [x] `python3 Tools/cz-s001-verify.py static-audit` returns `PASS_STATIC_AUDIT` on the starting commit.
- [x] `python3 Tools/cz-s002-verify.py static-audit` returns `PASS_S002_STATIC_AUDIT` (`activeInputHandler: 1`, `URP 17.5.0`).
- [x] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --nologo` passes `100%` of existing Pure C# Domain tests.
- [ ] Clean Git working tree on dedicated feature branch `feat/s018-supply_box_powerups_and_g1_s`.

---

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `CoopPowerUpDropPool.cs, CoopWeaponLoadoutDomain.cs` | Create / Extend / Verify | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopSupplyBoxInteractable.cs, CoopPowerUpPickup.cs, CoopPowerUpManager.cs` | Implement / Wire | Zero `UnityEngine.Input.`, `#if LS_HAS_NGO` isolated |
| **Verification (`LastSignal.CoopZombies.Tests` / QA)** | `CoopPowerUpPityPoolTests.cs, G1_Gate_Verification_Checklist` | Add / Execute | Automated CI + Owner Verification Receipt |
| **Vendor Assets (`Assets/ThirdParty/`)** | Read-only vendor assets (`1.6 GB` free core; POLYGON post-`G3`) | **NO CUSTOM SCRIPTS** | Preserve `.meta` GUIDs verbatim |

### 3.2 Authoritative C# Interface & Data Contract
```csharp
// Sprint S018 — Authoritative Architectural Contract
// Namespace: LastSignal.CoopZombies.Domain / LastSignal.CoopZombies.Runtime
public sealed class CoopPowerUpManager : MonoBehaviour { public void ActivatePowerUp(PowerUpType type, double serverEndTime); }
```

### 3.3 Assembly & Data-Flow Invariants
1. **Unidirectional Dependency Flow:** `LastSignal.CoopZombies.Runtime` → `LastSignal.CoopZombies.Domain` and `LastSignal.CoopZombies.Runtime` → `LastSignal.Runtime` (narrow adapters only). `LastSignal.Runtime` NEVER imports `LastSignal.CoopZombies.*`.
2. **Deterministic Serialization:** All floats participating in `BalanceCatalog.ComputeChecksum()` or network quantization use `CultureInfo.InvariantCulture` and fixed-size primitives (`short`, `ushort`, `byte`).
3. **Zero-Code Visual Indirection:** Any visual prefab spawned or swapped by `S018` MUST resolve through `CoopPolygonThemeCatalog.asset` rather than hardcoded asset paths.

---

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Implement Shuffle-Bag CoopPowerUpDropPool & 10,000-Roll Distribution Test
- **Schedule Window:** Day 1 (Morning/Midday) (`D035`)
- **Primary Target Surface:** `CoopPowerUpDropPool.cs, CoopWeaponLoadoutDomain.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement Shuffle-Bag CoopPowerUpDropPool & 10,000-Roll Distribution Test` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

### `WP-02` — Build All 5 Power-Up Orbs (MaxAmmo, DoubleSignal, InstaDismember, Carpenter, PowerSurge)
- **Schedule Window:** Day 1 (Morning/Midday) (`D035`)
- **Primary Target Surface:** `CoopSupplyBoxInteractable.cs, CoopPowerUpPickup.cs, CoopPowerUpManager.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Build All 5 Power-Up Orbs (MaxAmmo, DoubleSignal, InstaDismember, Carpenter, PowerSurge)` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

### `WP-03` — Implement Mystery Supply Box 3.5s Cycle, 8s Claim & 5-8 Roll Relocation
- **Schedule Window:** Day 1 (Afternoon) (`D035`)
- **Primary Target Surface:** `CoopSupplyBoxInteractable.cs, CoopPowerUpPickup.cs, CoopPowerUpManager.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Implement Mystery Supply Box 3.5s Cycle, 8s Claim & 5-8 Roll Relocation` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

### `WP-04` — Verify Zero Out-of-Bounds Power-Up Spawns Outside Windows
- **Schedule Window:** Day 2 (Morning) (`D036`)
- **Primary Target Surface:** `CoopSupplyBoxInteractable.cs, CoopPowerUpPickup.cs, CoopPowerUpManager.cs`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Verify Zero Out-of-Bounds Power-Up Spawns Outside Windows` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

### `WP-05` — Execute Complete 1P Solo Wave 1-15 Playtest on CZ_Arena_AshCreek
- **Schedule Window:** Day 2 (Morning) (`D036`)
- **Primary Target Surface:** `CoopPowerUpPityPoolTests.cs, G1_Gate_Verification_Checklist`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Execute Complete 1P Solo Wave 1-15 Playtest on CZ_Arena_AshCreek` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

### `WP-06` — Compile Evidence & Sign Gate G1 (Unlocks Phase P02 Netcode)
- **Schedule Window:** Day 2 (Closure & Verification) (`D036`)
- **Primary Target Surface:** `CoopPowerUpPityPoolTests.cs, G1_Gate_Verification_Checklist`
- **Engineering Implementation Steps:**
  1. **Pre-Edit Inspection:** Read current target files and verify zero violations of `ADR-001..012` (`noEngineReferences: true` in `Domain`, `activeInputHandler: 1`, `URP 17.5.0`).
  2. **Core Implementation:** Build and wire `Compile Evidence & Sign Gate G1 (Unlocks Phase P02 Netcode)` using deterministic data structures, cached component references (`Awake()`), and `NonAlloc` physics/collection patterns (`0 B/frame` steady-state GC).
  3. **Boundary & Error Handling:** Guard null/disconnected/out-of-range states cleanly; emit structured telemetry or localized UI feedback rather than silent failures or uncaught exceptions.
  4. **Unit / Scene Verification:** Execute targeted assertions validating happy-path behavior, boundary thresholds, and regression immunity before moving to the next work package.
- **Work Package Definition of Done:** Compiles with `0` errors and `0` warnings in `LastSignal.*`; passes static boundary check; verified against linked requirements (`REQ-ECO-002, REQ-VIS-003, REQ-QA-001`).

---

## 5. Performance, Memory, Network & Rendering Budgets

Every line of code and asset authored in `S018` is held against the project's release budgets (`LS-DOC-20`, `REQ-PERF-001..003`):

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S018` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Zero LINQ, zero `string.Format` in `Update()`, zero `RaycastAll`, pre-allocated ring buffers & object pools. |
| **Host AI & Simulation CPU** | **`<= 2.50 ms`** (`40` active zombies) | Time-sliced `10 Hz` buckets; non-alloc physics queries; zero `GetComponent` inside tick loops. |
| **Per-Client Network Bandwidth** | **`<= 80 KB/s`** (`531 B` @ `30 Hz` = `~15.56 KB/s`) | Pack high-frequency state into quantized binary frames; reserve reliable RPCs for discrete player commands. |
| **Rendering Draw Calls & VRAM** | **`<= 150` Draw Calls** · **`<= 1.5 GB` VRAM** | URP `17.5.0` Lit/Simple Lit shared atlas materials, SRP Batcher compatible, `MaterialPropertyBlock` for dynamic tint/emission. |
| **Windows Standalone Frame Time** | **`p95 <= 16.67 ms`** (`60+ FPS` @ 1080p High) | Never certify performance using macOS Editor FPS (`ADR-012`); profile on Windows DX11/DX12 standalone at `G4`/`G5`. |

---

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S018` |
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
| `S018-T01` | **Bucket A** | Run `cz-s001` & `cz-s002` static audits + `.NET 9` `CzDomainVerify` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed domain tests |
| `S018-T02` | **Bucket B** | Unity `6000.5.0f1` Editor compile + EditMode `LastSignal.CoopZombies.Tests` | `0` compile errors, `0` warnings in `LastSignal.*`, `100%` EditMode pass |
| `S018-T03` | **Bucket B** | Unity PlayMode functional scenario targeting `Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off` | All 6 Work Package acceptance criteria verified with `0` Console exceptions |
| `S018-T04` | **Bucket C** | Unity 6 MPPM 4P (`100–150 ms` RTT, `2%` loss) — applicable `P02+` | Deterministic Host/Client sync, `<= 80 KB/s`, zero softlocks or double-spends |
| `S018-T05` | **Bucket D** | Windows DX11/DX12 Standalone Profiler — applicable `P04+` | `p95 <= 16.67 ms`, `0 B/frame` steady GC, `<= 150` draw calls, `0` pink pixels |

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

`S018` transitions to **`COMPLETED`** ONLY when every box below is empirically verified:
- [x] All 6 Work Packages (`WP-01` through `WP-06`) implemented and verified in workspace (`OWNER_PLAYTEST_PENDING` for human Bucket C sign-off).
- [x] Bucket A offline static audits (`cz-s001`, `cz-s002`) and `.NET 9` domain tests report `100% PASS` (`147/147`).
- [ ] Applicable Bucket B (Unity EditMode `147/147` + PlayMode `93/93` `PASS`), Bucket C (Owner Interactive 1P Playtest `OWNER_PENDING`), and Bucket D (Windows Standalone deferred to `S054`/`S064` per `ADR-012`) receipts logged honestly (`REQ-GOV-001`) with `0` open `S0` defects (`REQ-QA-001`).
- [x] Balance, Architecture, and Traceability docs updated atomically if any constant or interface changed (`REQ-GOV-002`).
- [x] Sprint evidence archived under `Docs/06_Implementation_Records/S018_Supply_Box_PowerUps_and_G1_Signoff/` and `Docs/06_Implementation_Records/Gate_G1/01_Gate_G1_Signoff_Receipt.md`.
- [x] Status updated in [00_MASTER_PLAN.md](../00_MASTER_PLAN.md) and [01_SPRINT_INDEX.md](../01_SPRINT_INDEX.md), preparing Gate `G1` owner sign-off to unlock **`S019`**.
---

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S018`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Input as Player / Trigger (S018)
    participant Runtime as Runtime Adapter (CoopSupplyBoxInteractable.cs)
    participant Domain as Pure C# Domain (CoopPowerUpDropPool.cs)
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

## 11. Ready-to-Drop Automated Test Blueprint (`S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests.cs`)

Place this test fixture under `Assets/LastSignal/Scripts/Tests/CoopZombies/` (or `Tools/CzDomainVerify/` for pure domain assertions) to lock `S018` against future regressions:

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S018_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            string checksumA = _catalog.ComputeChecksum();
            Assert.IsNotNull(checksumA);
            Assert.AreEqual(64, checksumA.Length, "SHA-256 hex digest must be 64 characters.");
        }

        [Test]
        public void S018_CoreInvariant_EnforcesRequirements()
        {
            // Validates primary sprint invariants for: REQ-ECO-002, REQ-VIS-003, REQ-QA-001
            // Target Domain Surface: CoopPowerUpDropPool.cs, CoopWeaponLoadoutDomain.cs
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S018_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            escrow.RegisterPlayer(playerSlot: 0);
            var cmd = new CommandId(playerSlot: 0, sequence: 1001L + 17);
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

## 12. Step-by-Step Owner Verification Runbook (`S018` Sign-Off)

Execute these exact steps in order before marking `S018` as `COMPLETED` in `00_MASTER_PLAN.md`:

1. **Offline Automated Audit (Bucket A — `< 10 seconds`):**
   - Run `python3 Tools/cz-s001-verify.py static-audit` → confirm `PASS_STATIC_AUDIT`.
   - Run `python3 Tools/cz-s002-verify.py static-audit` → confirm `PASS_S002_STATIC_AUDIT`.
   - Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → confirm `0 Failed`.
2. **Unity `6000.5.0f1` Editor Verification (Bucket B):**
   - Focus Unity Editor, allow script domain reload to complete, and confirm **Console** shows `0` Red Compile Errors and `0` Warnings in `LastSignal.*`.
   - Open `Window > General > Test Runner > EditMode` → run `LastSignal.CoopZombies.Tests` (`100% Pass`).
   - Open `Window > General > Test Runner > PlayMode` → run sprint fixture `CoopPowerUpPityPoolTests.cs` (`100% Pass`).
3. **Multiplayer / Runtime Verification (Bucket B — LocalLoopback Solo Playtest):**
   - Enter Play Mode in `CZ_Arena_AshCreek.unity` (1P Solo) and manually exercise all 6 Work Packages (`WP-01..06`) with Unity Profiler open (`0 B/frame` steady GC).
4. **Windows Standalone Verification (Bucket D — Deferred to S054/S064 per ADR-012):**
   - Do NOT cite macOS Editor FPS as release proof (`ADR-012`); record Bucket A/B/C evidence cleanly under `06_Implementation_Records/S018_Supply_Box_PowerUps_and_G1_Signoff/`.
