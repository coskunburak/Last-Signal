---
doc_id: LS-DOC-03
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_BOUNDARY_V4
implementation_status: S001_VERIFIED / HYBRID_BRIDGE_S005_S018 / NGO_S019_S030
traceability: [REQ-ARC-001, REQ-ARC-002, ADR-002, ADR-008, ADR-011]
---

# System Architecture Overview: Hexagonal Pure C# Domain & Modular Runtime (`118` Active Scripts)

> **Verified Repository Baseline (`2026-12-02`):** Unity `6000.5.0f1` · **URP `17.5.0`** · **New Input System ONLY (`activeInputHandler: 1`)** · **`Assets/`: `1.7 GB`** (`Assets/LastSignal`: `43 MB` · `Assets/ThirdParty`: `1.6 GB`) · **`118` Active C# Scripts** (`9` Domain + `9` Co-op Runtime + `2` Co-op Editor + `7` Test Fixtures [`25` unit tests] + `91` Modular `LastSignal.Runtime`).

---

## 1. Hexagonal Clean Architecture & Dependency Direction

Project: Last Signal enforces a **strictly acyclic, four-tier assembly architecture** so game rules, economy, wave math, binary netcode framing, lag-compensation geometry, and SHA-256 profile persistence execute headlessly in `.NET 9` (`< 1.0 s`) while Unity presentation, URP `17.5.0` rendering, `OpenFracture` dismemberment, and Unity NGO `2.x` transport sit cleanly on the outer adapter ring.

```mermaid
flowchart TD
    subgraph Ring0["Ring 0: Pure C# Domain (noEngineReferences: true)"]
        Domain["LastSignal.CoopZombies.Domain (9 C#)<br/>CoopIdentifiers · BalanceCatalog · WaveDirectorDomain<br/>CoopEconomyEscrow · CoopWeaponLoadoutDomain · LagCompensationBuffer<br/>NetcodeProtocol · ICoopNetworkTransport · MetaProfileStore"]
    end

    subgraph Ring1["Ring 1: Co-op Orchestration & Adapters"]
        CZRT["LastSignal.CoopZombies.Runtime (9 C#)<br/>CoopZombieMatchController · CoopPlayerController · CoopZombieAgent<br/>CoopInteractables · CoopZombiesHud · CoopPolygonThemeCatalog<br/>ConditionalTransportAdapters (LS_HAS_NGO) · CoopNetcodeSpikeHarness · ArtBenchmarkController"]
    end

    subgraph Ring2["Ring 2: Modular URP Core (91 C# across 10 Folders)"]
        ModRT["LastSignal.Runtime (91 C#)<br/>AI · Audio · Character · Combat · Input<br/>Interaction · Noise · Player · Rendering · VFX"]
    end

    subgraph Verification["Verification & Tooling"]
        Tests["LastSignal.CoopZombies.Tests (7 Fixtures / 25+ Tests)"]
        Editor["LastSignal.CoopZombies.Editor (2 Authoring Menus)"]
        Tools["Tools/cz-s001-verify.py & cz-s002-verify.py"]
    end

    CZRT -->|"Direct Calls (Pure C#)"| Domain
    CZRT -->|"Narrow Adapters (S005-S018)"| ModRT
    Tests --> Domain
    Editor --> CZRT
    Tools -.->|"Static Boundary Audit"| Ring0
    Tools -.->|"Input & URP Audit"| Ring1
```

### 1.1 Hard Dependency Rules (`REQ-ARC-001`, `REQ-ARC-002`)
1. `LastSignal.CoopZombies.Domain` references **NOTHING** (`"references": []`, `"noEngineReferences": true`).
2. `LastSignal.Runtime` (`91` scripts) NEVER references `LastSignal.CoopZombies.Runtime` (zero circular dependencies).
3. `LastSignal.CoopZombies.Runtime` bridges `Domain` to `LastSignal.Runtime` exclusively through narrow adapters (`WeaponRuntimeAdapter`, `ZombieRuntimeAdapter`, `NgoTransportAdapter`).
4. `Assets/ThirdParty/` (`1.6 GB`) is immutable to custom code (`0` custom `.cs` scripts allowed).

---

## 2. Verified Script Inventory (`118` Active Scripts)

### 2.1 Co-op Zombies Core (`27` Scripts)
| Assembly | Count | Exact Script Manifest | Primary Responsibility |
|---|---:|---|---|
| **`LastSignal.CoopZombies.Domain`** | `9` | `CoopIdentifiers.cs`, `BalanceCatalog.cs`, `WaveDirectorDomain.cs`, `CoopEconomyEscrow.cs`, `CoopWeaponLoadoutDomain.cs`, `LagCompensationBuffer.cs`, `NetcodeProtocol.cs`, `ICoopNetworkTransport.cs`, `MetaProfileStore.cs` | Authoritative zero-Unity game rules, SHA-256 balance checksum, idempotent escrow, `<= 200 ms` hitbox rewind, `531B` binary snapshot codec, atomic profile persistence. |
| **`LastSignal.CoopZombies.Runtime`** | `9` | `CoopZombieMatchController.cs`, `CoopPlayerController.cs`, `CoopZombieAgent.cs`, `CoopInteractables.cs`, `CoopZombiesHud.cs`, `CoopPolygonThemeCatalog.cs`, `ConditionalTransportAdapters.cs`, `CoopNetcodeSpikeHarness.cs`, `ArtBenchmarkController.cs` | Match lifecycle orchestrator, New Input System FPS controller, 9 arena stations, HUD, zero-code POLYGON prefab catalog, `LocalLoopback` / `NgoTransportAdapter` (`LS_HAS_NGO`). |
| **`LastSignal.CoopZombies.Editor`** | `2` | `CoopZombiesArenaAuthoringMenu.cs`, `CoopS002AuthoringMenu.cs` | Automated generation of `CZ_Arena_AshCreek.unity`, `CoopPolygonThemeCatalog.asset`, Netcode Spike & Art Benchmark validation scenes. |
| **`LastSignal.CoopZombies.Tests`** | `7` | `CoopZombiesArchitectureBoundaryTests.cs`, `WaveDirectorDomainTests.cs`, `CoopEconomyEscrowTests.cs`, `CoopWeaponLoadoutTests.cs`, `LagCompensationBufferTests.cs`, `NetcodeSpikeCodecTests.cs`, `MetaProfileStoreTests.cs` | `25` passing offline `.NET 9` unit tests (expanding to `80+` across `S004–S042`). |

### 2.2 Modular `LastSignal.Runtime` Core (`91` Scripts across `10` Folders)
| Folder (`Assets/LastSignal/Scripts/Runtime/`) | Key Production Modules | Bridge Sprint(s) |
|---|---|---|
| **`AI/`** | `ZombieController`, `ZombieNavigation`, `ZombieHealth`, `ZombieDismemberment` (`OpenFracture`), `ZombieLocalizedWounds`, `ZombieAuditoryMemory`, `ZombieAudioPresenter`, `ZombieDefinition` | `S013–S016` (`P01`) |
| **`Combat/`** | `WeaponController` (5-stage reload, ballistics, recoil), `WeaponDefinition`, `WeaponRuntimeState`, `WeaponAudioPresenter`, `MeleeAttackResolver`, `MeleeWeaponController`, `MeleeWeaponPresenter`, `PlayerCombatController`, `IDamageable` | `S005–S010` (`P01`) |
| **`Character/`** | `FirstPersonWeaponGrip`, `CharacterWeaponRig`, Arm/Hand IK & weapon sockets, `CharacterInspectionCamera` | `S008` (ViewModel) & `S046` (POLYGON ArmIK) |
| **`Player/`** | `PlayerInputReader` (New Input System), `FirstPersonLook`, `PlayerLocomotionPresenter` | `S005`, `S022` |
| **`Audio/`** | `ProductionAudio` (Priority Voice Bus), `FootstepAudioPresenter` | `S011` |
| **`Noise/`** | `GameplayNoiseSystem`, `GameplayNoiseEvent`, `GameplayNoiseContext` (Noise Decoy & Howler) | `S016` |
| **`VFX/`** | Blood bursts, tracers, `CosmeticCasingPool`, `ZombieLocalizedWounds` decals | `S012`, `S014` |
| **`Interaction/`** | Core interaction interfaces & raycast helpers | `S017` |
| **`Input/`** | `UiFocus` cursor/action-map arbiter | `S034`, `S037` |
| **`Rendering/`** | `RenderPipelineAdapter` (pure `URP 17.5.0`) | `S002`, `S033`, `S050` |

---

## 3. Tick Execution Order & Simulation Loop

To guarantee deterministic simulation between 1P Solo (`LocalLoopback`) and 4P Co-op (`Unity NGO 2.x`), `CoopZombieMatchController` enforces a fixed `30 Hz` network simulation step (`dt = 0.03333 s`) decoupled from rendering (`60–144+ FPS`):

1. **Input Sampling (Render Frame):** `PlayerInputReader` captures New Input System actions and accumulates look delta.
2. **Fixed Network Tick (`30 Hz`):**
   - Client builds `CoopMovementInputFrame`, predicts locally, and queues to transport.
   - Host drains incoming `CommandId` economy/interaction/fire RPCs sequentially.
   - Host executes `LagCompensationBuffer.RecordFrame(serverTick, activeZombies)` BEFORE advancing AI, or right after AI movement so tick indices align cleanly.
   - Host ticks `WaveDirectorDomain`, `PlayerMatchLedger.AdvanceDownedDecay`, `CoopRelayQuestDomain`, and time-sliced `NavMeshAgent` buckets (`10` zombies/bucket).
   - Host encodes `CoopSnapshotCodec` (`<= 531 B`) and broadcasts via `ICoopNetworkTransport`.
3. **Render Interpolation (`Update`):** Remote players and up to `40` zombies interpolate smoothly across the `100 ms` snapshot buffer (`0 B/frame` GC).

---

## 4. Automated Boundary & CI Verification

```bash
# Enforces noEngineReferences, zero ThirdParty scripts, zero orphan .meta
python3 Tools/cz-s001-verify.py static-audit

# Enforces activeInputHandler: 1, zero UnityEngine.Input., pure URP 17.5.0
python3 Tools/cz-s002-verify.py static-audit

# Executes headless Pure C# Domain verification suite (.NET 9)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
---

## Deep Engineering Implementation Appendix (`01_System_Architecture_Overview`)

> **Scope:** Production-level engineering reference extending `03_Technical_Architecture/01_System_Architecture_Overview.md` (`Technical Architecture`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `01_System_Architecture_Overview` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `01_System_Architecture_Overview` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `01_System_Architecture_Overview` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `01_System_Architecture_Overview`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `01_System_Architecture_Overview`:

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
