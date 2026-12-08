---
doc_id: LS-PLAN-P02
phase_id: P02
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
sprints: S019–S030
days: D037–D060
paid_assets: "0 (Asset-Free)"
exit_gate: G2
---

# Phase `P02` — Unity NGO 2.x Co-op Netcode, CSP, Lag-Comp & Authority (`S019–S030` · `D037–D060`)

> **Exit Gate:** **`G2`** · **Paid Assets:** `0 (Asset-Free)` · **Sprint Count:** `12` Micro-Sprints (`24` Engineering Days)
> **Phase Mission:** Install Unity Netcode for GameObjects 2.x (LS_HAS_NGO), wire NgoTransportAdapter + 531B CoopSnapshotCodec at 30 Hz (<=80 KB/s), Client-Side Prediction, Host LagCompensationBuffer (<=200 ms), idempotent CommandId Escrow RPCs, 45s Downed/Revive with Perk Decay, Disconnect scaling, and pass Unity 6 MPPM 4P 100-150ms stress gate.

---

## 1. Phase Strategic Objectives & Architectural Position

Phase `P02` occupies a critical milestone in Project: Last Signal's **7-Phase, 72-Sprint, 3–6 Month** production architecture. Entering cleanly from **`P01`**, this phase delivers `12` tightly scoped 2-day engineering micro-sprints designed for high-velocity solo/core-team + AI-agent execution while maintaining strict zero-regression discipline across Unity `6000.5.0f1`, `URP 17.5.0`, New Input System (`activeInputHandler: 1`), and Pure C# Domain isolation (`noEngineReferences: true`).

```mermaid
flowchart LR
    In["Entry from P01"] --> Exec["Phase P02: 12 Micro-Sprints<br/>(S019–S030)"]
    Exec --> GateCheckGate {p_gate}<br/>0 Open S0 Defects?
    GateCheck -->|PASS| Out["Unlock P03"]
    GateCheck -->|BLOCKED| Fix["S0 Burn-Down & Re-Audit"]
    Fix --> GateCheck
```

---

## 2. Complete Phase Sprint Roster (`S019–S030`)

| Sprint | Title | Status | Traceability | Core Deliverable Focus |
|---|---|---|---|---|
| [S019](../sprints/S019_NGO_Package_Install_and_Bootstrap.md) | Unity NGO 2.x Package Install, LS_HAS_NGO Activation & NetworkManager Bootstrap | `OWNER_PLAYTEST_PENDING` | `D-002, REQ-NET-001, ADR-001` | Install com.unity.netcode.gameobjects (2.x) and com.unity.multiplayer.playmode (MPPM), verify automatic LS_HAS... |
| [S020](../sprints/S020_NgoTransportAdapter_and_Solo_Parity.md) | NgoTransportAdapter & LocalLoopbackTransportAdapter Dual-Mode Parity | `OWNER_PLAYTEST_PENDING` | `ADR-001, D-002, REQ-VIS-001` | Implement production NgoTransportAdapter behind #if LS_HAS_NGO using CustomMessagingManager for binary frames ... |
| [S021](../sprints/S021_CoopSnapshotCodec_30Hz_Integration.md) | CoopSnapshotCodec (531B Binary Framing) & 30 Hz Simulation Tick Loop | `OWNER_PLAYTEST_PENDING` | `REQ-NET-001, REQ-PERF-003` | Wire Pure C# CoopSnapshotCodec (531B ceiling: 7B header + 44B players + 480B zombies) into the fixed 30 Hz Hos... |
| [S022](../sprints/S022_Client_Side_Prediction_and_Reconciliation.md) | Client-Side Prediction (CSP), Input Buffering & Smooth Reconciliation | `OWNER_PLAYTEST_PENDING` | `REQ-INP-001, REQ-NET-001` | Implement 64-tick Client-Side Prediction ring buffer, redundant 3-frame input packets to survive 2% packet los... |
| [S023](../sprints/S023_Host_LagCompensation_and_Hitbox_History.md) | Host LagCompensationBuffer (<=200ms Rewind) & Hitbox Ring Buffer | `OWNER_PLAYTEST_PENDING` | `REQ-NET-001, REQ-CMB-001` | Connect Pure C# LagCompensationBuffer (16-tick ring buffer, hard 200ms rewind clamp) to Host zombie transforms... |
| [S024](../sprints/S024_Remote_Player_3P_Interpolation.md) | Remote Player 3P Rig Interpolation, Aim Pitch/Yaw & Flashlight Sync | `COMPLETED` | `ADR-004, REQ-ENV-001` | Build remote 3P player puppet interpolation driven by 11B player snapshot entries (position, yaw/pitch upper-b... |
| [S025](../sprints/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync.md) | Remote Zombie Interpolation (<=40 Active), AnimState & DismemberMask Sync | `COMPLETED` | `REQ-AI-001, REQ-CMB-002, REQ-NET-001` | Drive up to 40 remote client zombie puppets purely from 12B snapshot entries with zero NavMeshAgents on client... |
| [S026](../sprints/S026_Host_Authoritative_Escrow_RPCs.md) | Host-Authoritative CoopEconomyEscrow RPCs & CommandId Idempotency Lock | `COMPLETED` | `ADR-011, REQ-ECO-001, REQ-DAT-002` | Wire every SP and Salvage transaction through Host-authoritative reliable RPCs carrying monotonic CommandId(Pl... |
| [S027](../sprints/S027_Networked_Arena_Interactables.md) | Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock | `COMPLETED` | `REQ-INT-001, REQ-PRK-001, D-003` | Replicate all 8 arena station types over NGO 2.x with persistent NetworkVariables for Wave 1-3 late-joiners, S... |
| [S028](../sprints/S028_Networked_Downed_Revive_and_Spectator.md) | Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator | `COMPLETED` | `REQ-SUR-001, REQ-VIS-004, REQ-INT-001` | Replicate the full 45-second Downed bleedout lifecycle, 15s grace + 10s LIFO Perk Decay, 4.0s/2.0s FieldMedic ... |
| [S029](../sprints/S029_Disconnect_Resilience_and_LateJoin.md) | Disconnect Scaling, Wave 1-3 Late-Join & Host-Drop Atomic XP Flush | `COMPLETED` | `REQ-NET-002, REQ-NET-003, REQ-SAV-001, D-003` | Harden all disconnect and late-join paths: client drop scales WaveDirectorDomain queue cleanly, unlocks held s... |
| [S030](../sprints/S030_MPPM_4P_Stress_Test_and_G2_Signoff.md) | Unity 6 MPPM 4P Stress Test (100-150ms + 2% Loss), Bandwidth Audit & Gate G2 | `COMPLETED` | `REQ-NET-001, REQ-NET-002, REQ-NET-003, REQ-QA-001` | Execute full 4-player Unity 6 MPPM Wave 1-20 soak under simulated 100-150ms RTT and 2% packet loss, certify ba... |

---

## 3. Phase Engineering Architecture & Technical Guardrails

1. **Asset-Free-First Compliance (`ADR-012`):** STRICT ZERO PAID ASSETS — No Synty POLYGON packs may be purchased or referenced until Gate G3 passes.
2. **Domain & Assembly Hygiene (`REQ-ARC-001`):** `LastSignal.CoopZombies.Domain` remains 100% engine-free (`noEngineReferences: true`), passing `.NET 9` `CzDomainVerify` after every single sprint in `P02`.
3. **Zero-Allocation Hot Paths (`REQ-PERF-003`):** Every runtime feature added in `P02` enforces `0 B/frame` steady-state GC, `NonAlloc` physics queries, and FIFO object pools (`24` limbs, `64` decals).
4. **Honest Evidence Segregation (`REQ-GOV-001`):** Offline static/domain checks (Bucket A), Unity Editor EditMode/PlayMode (Bucket B), Unity 6 MPPM 4P (Bucket C), and Windows DX11/DX12 Standalone profiling (Bucket D) are logged separately in `Docs/06_Implementation_Records/`.

---

## 4. Gate `G2` Exit Criteria & Verification Matrix

| Gate Criterion | Verification Bucket | Quantitative Pass Threshold | Blocker Severity if Failed |
|---|---|---|---|
| **All `12` Phase Sprints Completed** | All Buckets | `100%` of `S019–S030` marked `COMPLETED` with handoff records | `S0` (Gate Blocked) |
| **Static Boundary & Input Audits** | Bucket A | `cz-s001` (`PASS`) + `cz-s002` (`PASS`) + `0` orphan `.meta` | `S0` (Gate Blocked) |
| **Pure C# Domain Test Suite** | Bucket A & B | `100% PASS` in `.NET 9` & Unity EditMode TestRunner | `S0` (Gate Blocked) |
| **Live Runtime / Multiplayer / Perf Proof** | Bucket B / C / D | Zero crashes, zero softlocks, zero double-spends, target FPS/bandwidth met | `S0` (Gate Blocked) |
| **Documentation & Balance Sync (`REQ-GOV-002`)** | Governance | `BalanceCatalog.cs`, `14_Balance_Catalog_BL_CZ.md` & Traceability 100% synced | `S1` (Must Resolve) |

---

## 5. Phase Risk Register & Contingency Plan

| Risk | Probability / Impact | Mitigation Built into `P02` |
|---|---|---|
| Sprint velocity slips on complex Unity/NGO/URP integration | Medium / Medium | 2-day micro-sprint granularity isolates blockers immediately; `11_Capacity_Reserve_Template.md` absorbs `15%` buffer. |
| Subtle regression in earlier phase functionality | Medium / High | Mandatory Bucket A + regression test execution at the end of every sprint (`WP-06`). |
| Unverified assumptions carried into Gate `G2` | Low / High | Gate `G2` requires a signed `07_Phase_Gate_Template.md` receipt with actual log transcripts (`REQ-GOV-001`). |

---

## 6. Phase Closure & Handoff to `P03`

Upon signing Gate `G2`:
1. Tag Git milestone `gate-g2-p02` on the verified commit.
2. Archive Gate `G2` receipt under `Docs/06_Implementation_Records/Gate_G2/`.
3. Update `00_MASTER_PLAN.md` and `01_SPRINT_INDEX.md` to activate `P03`.
---

## Deep Engineering Implementation Appendix (`P02_Unity_NGO_Coop_Netcode`)

> **Scope:** Production-level engineering reference extending `05_Production_Plan/phases/P02_Unity_NGO_Coop_Netcode.md` (`Phase Blueprint`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `P02_Unity_NGO_Coop_Netcode` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `P02_Unity_NGO_Coop_Netcode` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

```csharp
// Standard zero-allocation profiling & telemetry instrumentation pattern
using Unity.Profiling;

namespace LastSignal.CoopZombies.Runtime.Diagnostics
{
    public static class CoopProfilerMarkers
    {
        public static readonly ProfilerMarker HostTick         = new("LastSignal.Host.Tick30Hz");
        public static readonly ProfilerMarker SnapshotEncode   = new("LastSignal.Net.SnapshotEncode531B");
        public static readonly ProfilerMarker LagCompRewind    = new("LastSignal.Net.LagCompRewind200ms");
        public static readonly ProfilerMarker ZombieAiBucket   = new("LastSignal.AI.TimeSlicedBucket");
        public static readonly ProfilerMarker BallisticsQuery  = new("LastSignal.Combat.DualRaycastNonAlloc");
        public static readonly ProfilerMarker HudDirtyRefresh  = new("LastSignal.UI.HudDirtyRefresh");
    }
}
```

### A.3 Cross-Platform & Multiplayer Edge-Case Resilience Checklist

| Edge Case Category | Scenario Trigger | Required Production Behavior | Verification Bucket |
|---|---|---|---|
| **Locale & Culture** | Turkish OS (`tr-TR`) client joins English (`en-US`) Host | `BalanceCatalog.ComputeChecksum()` and JSON serialization use `CultureInfo.InvariantCulture` — zero comma/dot mismatch. | Bucket A & C |
| **Late-Join (`D-003`)** | 4th player joins via Steam Invite on Wave `2` | `NetworkVariable`s immediately replicate open Zone Doors, `PowerOnline`, Barricade plank counts, and active Relay progress. | Bucket C (`S027`/`S029`) |
| **Host Disconnect (`REQ-NET-003`)** | Host process terminates mid-Wave `14` | Clients display clear Host-Disconnect modal and atomically flush earned XP & Weapon Mastery via `MetaProfileStore.FlushHostDropProgress`. | Bucket C (`S029`) |
| **Client Disconnect (`REQ-NET-002`)** | 2 clients drop mid-Wave `11` | `WaveDirectorDomain.OnPlayerDisconnected` scales pending spawn queue proportionally; held Supply Box / Revive locks release cleanly. | Bucket A & C |
| **Input Focus Loss** | Alt-Tab or Steam Overlay opens while holding Fire/Sprint | `PlayerInputReader` clears all active hold states on `OnApplicationFocus(false)`; zero stuck weapons or runaway movement. | Bucket B & D |
| **Accessibility Parity (`REQ-UI-001`)** | `Reduced Gore = ON` + `Deuteranopia` palette + `Low` quality | Flesh/blood decals hidden, `0.85 m/s` Crawlers 100% preserved, 4-tier hitmarkers & `15–30 m` silhouettes remain crisp. | Bucket B & D (`S051`) |
| **Save Corruption (`REQ-SAV-001`)** | Power loss truncates `profile.json` mid-write | `MetaProfileStore` detects SHA-256 mismatch on boot, restores `profile.json.bak` transparently, and logs recovery event. | Bucket A (`MetaProfileStoreTests`) |

### A.4 Operational Sign-Off & Cross-Document Links
- **Master Architecture Constitution:** [01_Decisions_and_Scope.md](../../01_Governance_and_Vision/01_Decisions_and_Scope.md) (`ADR-001..012`, `D-001..D-008`)
- **Requirements Traceability:** [03_Requirements_Traceability.md](../../01_Governance_and_Vision/03_Requirements_Traceability.md) (`REQ-*` → Code → `S001–S072` → `G0–G6`)
- **Single Source of Balance Truth:** [14_Balance_Catalog_BL_CZ.md](../../02_Game_Design/14_Balance_Catalog_BL_CZ.md) (`BL-CZ-*` ↔ `BalanceCatalog.cs`)
- **72-Sprint Execution Plan:** [00_MASTER_PLAN.md](../00_MASTER_PLAN.md) & [01_SPRINT_INDEX.md](../01_SPRINT_INDEX.md)
- **Empirical Evidence Archive:** `06_Implementation_Records/` (`S001`, `S002`, `URP_Baseline` JSON audits)
---

### A.5 Detailed Production Execution Protocol & Gate Alignment (`G0` – `G6`)

To guarantee that `P02_Unity_NGO_Coop_Netcode` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `P02_Unity_NGO_Coop_Netcode`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `P02_Unity_NGO_Coop_Netcode`:

```bash
# Step 1: Verify Pure C# Domain isolation, zero ThirdParty scripts, zero orphan .meta
python3 Tools/cz-s001-verify.py static-audit

# Step 2: Verify New Input System ONLY (activeInputHandler: 1) and URP 17.5.0 pipeline lock
python3 Tools/cz-s002-verify.py static-audit

# Step 3: Execute headless .NET 9 Pure C# Domain verification suite (fast CI feedback)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo

# Step 4: Verify no unformatted placeholders or broken relative links in Docs/
# (Executed automatically by Docs Package QA verifier before archiving)
```

### A.7 Authoritative Change History & Document Control

| Version | Date | Author / Role | Summary of Production Upgrade |
|---|---|---|---|
| `v3.0.0` | `2026-12-02` | Core Team | Initial v3.0 Low-Poly POLYGON Co-op Zombies baseline (`12` coarse sprints, `20–70` line summary docs). |
| `v4.0.0` | `2026-12-02` | Production Architecture Upgrade | Expanded to exhaustive `300+` line engineering specifications, Unity 6 URP `17.5.0` Forward+/GPU Resident Drawer/NGO `2.x` blueprints, and **72 Production-Level Micro-Sprints (`S001–S072`)**. |
