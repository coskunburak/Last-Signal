---
doc_id: LS-DOC-27
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: CONFIRMED_RUNBOOK_V4
---

# Autonomous Coding Agent Execution Runbook & Verification Discipline (v4.0)

> **Audience:** Human Project Owner + AI Coding Agents executing the **72-Sprint Production Plan (`S001–S072`)**.
> **Core Mandate:** Every sprint execution must preserve architectural purity (`noEngineReferences: true`), zero legacy leakage (`activeInputHandler: 1`, `URP 17.5.0`), Asset-Free-First discipline (`0` paid POLYGON before `G3`), and strict honesty between offline static checks and live Unity/MPPM/Windows verification (`REQ-GOV-001`).

---

## 1. Pre-Flight Context Loading Protocol

Before writing a single line of C# or modifying a Unity scene/prefab for sprint `S0xx`, execute this 4-step pre-flight sequence:

1. **Read Active Sprint Blueprint:** Open `Docs/05_Production_Plan/sprints/S0xx_*.md` in full. Verify all **Upstream Prerequisites** are marked `COMPLETED` in `06_Implementation_Records/`.
2. **Load Bound Specs:** Read only the `1–2` linked design/architecture docs listed in the sprint's YAML `traceability` header.
3. **Inspect Target Files:** Read the exact existing C# files and `.asmdef` files before proposing edits. Never invent method signatures or guess serialized field names.
4. **Verify Baseline Health:** Run the offline static audits and `.NET 9` domain suite before making changes so any regression is immediately isolated:
   ```bash
   python3 Tools/cz-s001-verify.py static-audit
   python3 Tools/cz-s002-verify.py static-audit
   dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --nologo
   ```

---

## 2. Six Non-Negotiable Architectural Guardrails (Anti-Scope-Creep)

### Guardrail 1 — Pure Arena Co-op Focus (`ADR-008`, `ADR-009`)
Never add open-world survival mechanics, hunger/thirst/temperature loops, free-form base building, drivable vehicles, or PvP code. All gameplay serves closed `120–160 m` round-based Co-op Zombies arenas with 2-slot firearms and `SP + Salvage` economy.

### Guardrail 2 — Pure `URP 17.5.0` & New Input System Only (`ADR-002`)
- Never reference `UnityEngine.Input` (e.g., `Input.GetKeyDown`, `Input.GetAxis`, `Input.mousePosition`). Use `UnityEngine.InputSystem` (`InputAction`, `PlayerInputReader`) exclusively.
- Never assign Built-in Standard shaders (`Standard`, `Legacy Shaders/*`) or HDRP packages. All materials use `Universal Render Pipeline/Lit` or `Universal Render Pipeline/Simple Lit`.

### Guardrail 3 — Pure C# Domain Isolation (`REQ-ARC-001`)
`Assets/LastSignal/Scripts/CoopZombies/Domain/` MUST NEVER contain `using UnityEngine;`, `using Unity.Netcode;`, or references to `LastSignal.Runtime`. Every domain rule (wave math, escrow transactions, 2-slot loadout, lag-comp rewind math, `531B` binary snapshot codec, SHA-256 meta persistence) must compile and pass in plain `.NET 9`.

### Guardrail 4 — Vendor Folder Immutability (`Assets/ThirdParty/`)
Never create, edit, or delete custom `.cs` scripts inside `Assets/ThirdParty/`. Never break `.meta` GUIDs in `Assets/ThirdParty/`. All game-specific prefab variants, materials, and adapters live under `Assets/LastSignal/`.

### Guardrail 5 — Asset-Free-First Firewall (`ADR-012`)
During `S001–S042` (`P00–P03`), never require paid Synty POLYGON assets, never hardcode `Assets/ThirdParty/POLYGON/` paths in runtime scripts, and always bind visual references through `CoopPolygonThemeCatalog.asset`.

### Guardrail 6 — Honest Evidence Segregation (`REQ-GOV-001`)
Always report verification in four distinct buckets and NEVER conflate them:
- **Bucket A (Offline Automated):** `cz-s001-verify.py`, `cz-s002-verify.py`, `.NET 9` `CzDomainVerify`.
- **Bucket B (Unity Editor Local):** Script compilation (`0` errors/warnings), Unity TestRunner EditMode & PlayMode.
- **Bucket C (Unity 6 MPPM 4-Player):** Multi-client sync, lag-comp under `100–150 ms` + `2%` packet loss, double-spend race tests, disconnect scaling.
- **Bucket D (Windows DX11/DX12 Standalone):** Retail build FPS (`p95 <= 16.67 ms`), draw calls (`<= 150`), VRAM (`<= 1.5 GB`), 2-hour soak.

---

## 3. Standard Sprint Execution Lifecycle

```mermaid
flowchart TD
    Start["1. Pre-Flight Baseline Audit"] --> Domain["2. Domain / Data Contract Changes<br/>(Pure C# + .NET 9 Unit Tests)"]
    Domain --> Adapter["3. Runtime Adapter / Bridge Implementation<br/>(Zero-Alloc Hot Paths + NGO Guards)"]
    Adapter --> Scene["4. Prefab / Scene / Catalog Wiring<br/>(CoopPolygonThemeCatalog + Editor Tools)"]
    Scene --> Audit["5. Post-Flight Static Audit & .NET 9 Tests"]
    Audit --> AuditPass{"All Automated<br/>Checks Green?"}
    AuditPass -->|No| Fix["Fix Violations Immediately"]
    Fix --> Audit
    AuditPass -->|Yes| Handoff["6. Generate Owner Handoff & Evidence<br/>(05_Daily_Handoff / 10_Verification_Handoff)"]
    Handoff --> Owner["7. Owner Unity Editor / MPPM / Windows Sign-Off"]
```

---

## 4. Mandatory Sprint Closure & Handoff Deliverables

Every completed sprint `S0xx` MUST produce or update:
1. **Clean Code & Tests:** All unit tests passing (`0` skipped, `0` warnings treated as noise), static audits returning `PASS`.
2. **Implementation Record:** Entry in `Docs/06_Implementation_Records/S0xx_<Name>/` containing exact changed files, test output transcripts, and any new ADRs or balance checksum deltas.
3. **Owner Verification Handoff:** Actionable 3–5 step Unity Editor / MPPM / Windows verification checklist using `Docs/07_Templates_and_Exports/templates/10_Verification_Handoff_Template.md`, specifying exact menu items, test suites, and pass/fail visual criteria.
4. **Master Plan Status Update:** Update sprint status (`PLANNED` → `IN_PROGRESS` → `OWNER_VERIFICATION` → `COMPLETED`) in `Docs/05_Production_Plan/00_MASTER_PLAN.md` and `01_SPRINT_INDEX.md`.

---

## 5. Detailed Failure-Mode Playbook for Coding Agents

### 5.1 Common Unity 6 + NGO 2.x + URP 17.5.0 Pitfalls & Preventive Rules

| Pitfall Category | Failure Symptom | Mandatory Preventive Action |
|---|---|---|
| **Assembly Cycles** | `CS0246` or circular `.asmdef` reference between `CoopZombies.Runtime` and `LastSignal.Runtime` | `LastSignal.Runtime` NEVER references `CoopZombies.*`. All integration flows one-way: `CoopZombies.Runtime` → `LastSignal.Runtime` via adapters (`WeaponRuntimeAdapter`, `ZombieRuntimeAdapter`). |
| **NGO `NetworkVariable` Misuse** | Calling `NetworkVariable.Value = x` on a client or before `OnNetworkSpawn()` throws `InvalidOperationException` | Mutate `NetworkVariable` strictly on `IsServer` after `OnNetworkSpawn()`. For high-frequency `30 Hz` entity transforms/zombies, use `CoopSnapshotCodec` via `CustomMessagingManager` instead of 40 individual `NetworkTransform` components. |
| **Input System Regression** | Adding `UnityEngine.Input.GetKeyDown` breaks `activeInputHandler: 1` builds with `InvalidOperationException` | Route 100% of input through `PlayerInputReader` and `InputActionReference` assets. Verify with `cz-s002-verify.py`. |
| **Physics Allocation Spikes** | `Physics.RaycastAll` or `OverlapSphere` allocates GC arrays every shot/tick, causing frame hitches on Wave 20 | Use `Physics.RaycastNonAlloc(ray, _hitBuffer, range, mask)` with pre-allocated `RaycastHit[16]` buffers. |
| **NavMesh on Remote Clients** | Leaving `NavMeshAgent` enabled on remote client zombie prefabs causes fighting between local pathfinding and `30 Hz` snapshots | Disable/strip `NavMeshAgent` on non-Host instances in `OnNetworkSpawn()` (`if (!IsServer) DisableHostOnlyComponents();`). |
| **URP Shader Stripping** | Custom/POLYGON materials turn magenta in Windows Standalone builds despite working in Editor | Keep `BatchRendererGroup Variants = Keep All` in Graphics Settings; verify all materials use `Universal Render Pipeline/Lit` or `Simple Lit`. |
| **False `PASS` Reporting** | Reporting Unity PlayMode or Windows 60 FPS as `PASS` based solely on `.NET 9` unit tests | Explicitly mark unexecuted Editor/MPPM/Windows checks as `OWNER_PENDING` per `REQ-GOV-001`. |

---

## 6. Step-by-Step Verification Command Reference

### 6.1 Bucket A — Offline Static & Domain Verification (Mandatory Every Sprint)
```bash
# Run from repository root:
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
**Expected Output Signatures:**
- `PASS_STATIC_AUDIT` (`0` boundary errors, `0` orphan `.meta`, `0` scripts in `Assets/ThirdParty/`)
- `PASS_S002_STATIC_AUDIT` (`0` legacy `UnityEngine.Input.`, `activeInputHandler: 1`, `URP 17.5.0` locked)
- `Passed! - Failed: 0, Passed: 25+` (growing as domain tests expand across `S001–S042`)

### 6.2 Bucket B — Unity Editor Local Verification (Owner / CI Headless)
```bash
# Optional Unity 6000.5.0f1 batchmode EditMode test runner command (when Unity CLI is available):
/path/to/Unity -batchmode -nographics -projectPath . \
  -runTests -testPlatform EditMode \
  -assemblyNames LastSignal.CoopZombies.Tests \
  -testResults Logs/editmode_results.xml \
  -logFile Logs/unity_editmode.log
```
**Expected Criteria:** Exit code `0`, `0` compile errors, `0` warnings in `LastSignal.*`, `100%` EditMode pass rate.

### 6.3 Bucket C — Unity 6 MPPM 4-Player Verification (`P02+`)
1. Open `Window > Multiplayer > Multiplayer Play Mode`.
2. Activate **3 Virtual Players** (Total = `1` Host + `3` Clients = `4P`).
3. Enable Network Simulator (`100–150 ms` RTT, `2%` packet loss, `15 ms` jitter).
4. Execute sprint-specific MPPM checklist (e.g., simultaneous `950 SP` Supply Box race test, `LagCompensationBuffer` headshot rewind, `45s` Downed/Revive, mid-wave Client Disconnect).
5. Capture `NetworkProfiler` screenshot verifying per-client bandwidth `<= 80 KB/s`.

### 6.4 Bucket D — Windows DX11/DX12 Standalone Profiling (`P04–P06`)
1. Build Windows x64 Standalone Player (`IL2CPP` or `Mono` Release with Autoconnect Profiler for dev capture, plus clean Retail build).
2. Run on reference spec (`RTX 3060 / 16 GB RAM`, `1080p High`, `4P` + `40` active zombies + `4` flashlights + Power On / Blackout).
3. Record `p50`, `p95`, and `p99` frame times, active draw calls (`<= 150`), Host AI CPU (`<= 2.5 ms`), GC Alloc (`0 B/frame` steady state), and VRAM (`<= 1.5 GB`).

---

## 7. Escalation & Stop-Work Triggers

An executing agent MUST immediately pause and request Project Owner input (rather than guessing or hacking around) if any of the following occur:
1. A sprint task cannot be completed without violating `ADR-001..012` or `D-001..D-008`.
2. A third-party asset in `Assets/ThirdParty/` is missing expected animations, rig bones, or `.meta` GUIDs.
3. A Unity package version conflict arises when installing `com.unity.netcode.gameobjects` (`S019`) or Steamworks SDK (`S036`).
4. A previous Gate (`G0–G5`) has an unresolved `S0` blocker (`REQ-QA-001`).
---

## Deep Engineering Implementation Appendix (`06_Agent_Execution_Runbook`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/06_Agent_Execution_Runbook.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `06_Agent_Execution_Runbook` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `06_Agent_Execution_Runbook` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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
- **Master Architecture Constitution:** [01_Decisions_and_Scope.md](../01_Governance_and_Vision/01_Decisions_and_Scope.md) (`ADR-001..012`, `D-001..D-008`)
- **Requirements Traceability:** [03_Requirements_Traceability.md](../01_Governance_and_Vision/03_Requirements_Traceability.md) (`REQ-*` → Code → `S001–S072` → `G0–G6`)
- **Single Source of Balance Truth:** [14_Balance_Catalog_BL_CZ.md](../02_Game_Design/14_Balance_Catalog_BL_CZ.md) (`BL-CZ-*` ↔ `BalanceCatalog.cs`)
- **72-Sprint Execution Plan:** [00_MASTER_PLAN.md](../05_Production_Plan/00_MASTER_PLAN.md) & [01_SPRINT_INDEX.md](../05_Production_Plan/01_SPRINT_INDEX.md)
- **Empirical Evidence Archive:** `06_Implementation_Records/` (`S001`, `S002`, `URP_Baseline` JSON audits)
---

### A.5 Detailed Production Execution Protocol & Gate Alignment (`G0` – `G6`)

To guarantee that `06_Agent_Execution_Runbook` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `06_Agent_Execution_Runbook`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `06_Agent_Execution_Runbook`:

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
