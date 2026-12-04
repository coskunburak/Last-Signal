---
doc_id: LS-DOC-20
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: TARGET_BUDGETS_V4
implementation_status: BUDGETS_DEFINED / PROFILING_S052_S054 / WINDOWS_SOAK_S064
traceability: [REQ-PERF-001, REQ-PERF-002, REQ-PERF-003, ADR-002, ADR-012]
---

# Performance Budgets, URP `17.5.0` Optimization & Build/CI Operations

> **Truthfulness Mandate (`REQ-PERF-001`, `ADR-012`):** macOS Editor FPS is NEVER accepted as release performance evidence. Final performance certification is measured exclusively on **Windows 10/11 DX11/DX12 Standalone Player** (`RTX 3060 / 16 GB RAM`, `1080p High`, **4 Players + 40 Active Zombies + 4 Active Flashlights + Power-On/Blackout**).

---

## 1. Hard Frame-Time, CPU, GPU, Memory & Network Budgets

| Subsystem | Hard Production Target | Engineering Strategy | Verification Sprint |
|---|---|---|---|
| **Total Frame Time (`1080p High`)** | **`p95 <= 16.67 ms`** (`60+ FPS`), `p99 <= 20.0 ms` | URP `17.5.0` Forward+, SRP Batcher, GPU Resident Drawer, Occlusion Culling | `S054`, `S064` |
| **Host AI & NavMesh (`40` Zombies)** | **`CPU <= 2.50 ms`** | `MaxActiveCap = 40`, 4-bucket `10 Hz` staggered updates, `RaycastNonAlloc` | `S016`, `S053` |
| **Network Bandwidth (Per Client)** | **`<= 80 KB/s`** (Measured core: `~15.56 KB/s`) | `531 B` `CoopSnapshotCodec` @ `30 Hz` + quantized `int16` transforms | `S021`, `S030` |
| **Steady-State GC Allocations** | **`0 B / frame`** during sustained wave combat | Object pools (`24` limbs, `64` decals, casings, VFX), cached HUD `StringBuilder`, zero LINQ | `S012`, `S053` |
| **Active Draw Calls (Arena View)** | **`<= 150` draw calls** | Shared POLYGON palette atlas materials, SRP Batcher, GPU Instancing, Baked + GPU Occlusion | `S052` |
| **VRAM / System RAM Footprint** | **`<= 1.5 GB` VRAM** · **`<= 3.5 GB` RAM** | Single-resident arena scenes, BC7/DXT5 compressed atlases, mipmap streaming | `S053` |

---

## 2. Unity 6 + URP `17.5.0` Optimization Configuration Checklist (`S052`)

1. **Universal Renderer (`PC_RPAsset.asset`):**
   - Rendering Path: **`Forward+`** (handles 4 player flashlights + courtyard floodlights cleanly without per-object light limit hits).
   - **SRP Batcher:** `Enabled` (verify 100% of POLYGON/arena shaders report *SRP Batcher Compatible*).
   - **GPU Resident Drawer:** `Instanced Drawing` + **GPU Occlusion Culling** enabled (`Project Settings > Graphics > BatchRendererGroup Variants = Keep All`; disable legacy Static Batching on instanced meshes).
   - **Volume Update Mode:** `Via Scripting` (invoke `UpdateVolumeStack` only on `ArenaLightingState` transitions, never every frame).
   - **Shadows:** `Max Distance = 55 m`, `2` Cascades (`High`), `1` Cascade (`Low/Med`); `Soft Shadows = Medium`.
   - **Spatial-Temporal Post-Processing (STP):** Optional upscaler exposed in Video Settings for lower-end GPUs (`GTX 1650` / Steam Deck).

---

## 3. Four-Stage CI & Release Build Pipeline (`REQ-PERF-003`)

1. **Stage 1 — Pre-Commit / Sprint Static Gate (Seconds):** `cz-s001-verify.py`, `cz-s002-verify.py`, `.NET 9` `CzDomainVerify`.
2. **Stage 2 — Unity Headless EditMode & PlayMode (Minutes):** `LastSignal.CoopZombies.Tests` + combat/AI/UI PlayMode suites.
3. **Stage 3 — Unity 6 MPPM 4P Integration (`P02–P03`):** `100–150 ms` RTT + `2%` packet loss stress validation.
4. **Stage 4 — Windows x64 Retail Build & 2-Hour Soak (`P04–P06`):** `IL2CPP` x64 Windows build, Steamworks depot upload via `steamcmd`, `2`-hour continuous 4P soak checking for memory leaks (`< 1%` RSS drift over 120 minutes).
---

## Deep Engineering Implementation Appendix (`05_Performance_and_Build_Ops`)

> **Scope:** Production-level engineering reference extending `03_Technical_Architecture/05_Performance_and_Build_Ops.md` (`Technical Architecture`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `05_Performance_and_Build_Ops` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `05_Performance_and_Build_Ops` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `05_Performance_and_Build_Ops` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `05_Performance_and_Build_Ops`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `05_Performance_and_Build_Ops`:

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
