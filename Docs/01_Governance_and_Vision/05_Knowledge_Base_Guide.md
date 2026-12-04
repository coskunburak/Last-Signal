---
doc_id: LS-DOC-26
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: ACTIVE_GUIDE_V4
---

# Knowledge Base Architecture, AI Context Packaging & NotebookLM Guide

> **Purpose:** Governs how human developers, coding agents (Cursor, Claude Code, Codex, Antigravity), and research notebooks (NotebookLM) ingest the **Project: Last Signal v4.0** documentation suite without context bloat, conflicting versions, or stale assumptions.

---

## 1. Documentation Topology & Single Source of Truth

The `Docs/` repository is structured into **7 deterministic layers** plus two root entrypoints:

| Layer / File | Role in Knowledge Base | Ingestion Strategy |
|---|---|---|
| `00_README.md` | Master navigation portal & live repository status snapshot | Always load first for orientation. |
| `00_MASTER_GDD.md` | Complete 16-chapter unified design & engineering bible | Load for holistic design reviews or NotebookLM single-file study. |
| `01_Governance_and_Vision/` | ADRs (`001–012`), Decisions (`D-001–008`), Traceability, Standards, Agent Runbook | Always include `01_Decisions_and_Scope.md` + `06_Agent_Execution_Runbook.md` in agent sessions. |
| `02_Game_Design/` | 14 deep vertical system specs (`300–450+` lines each) & `BL-CZ-*` catalog | Load **only** the `1–2` specs relevant to the active sprint. |
| `03_Technical_Architecture/` | 7 deep engineering specs (Assemblies, Commands, NGO Netcode, Persistence, Perf, Assets) | Load `01_System_Architecture_Overview.md` + specific subsystem spec (`03` for netcode, `04` for save). |
| `04_Art_and_Audio/` | POLYGON art guide, asset acceptance receipts, audio/VFX pipeline | Load during `S011–S012`, `S033`, and `P04 (S043–S054)`. |
| `05_Production_Plan/` | 7 Phases (`P00–P06`), 72 Micro-Sprints (`S001–S072`), Management (`01–07`), Master Plan | Load `00_MASTER_PLAN.md` + the **exact active sprint file** `sprints/S0xx_*.md`. |
| `06_Implementation_Records/` | Immutable empirical evidence (`S001`, `S002`, `URP_Baseline` JSON audits) | Read-only historical evidence; append new sprint records as completed. |
| `07_Templates_and_Exports/` | 11 operational templates, `MANIFEST.md`, `PACKAGE_QA.md`, `MASTER_REFERENCE.md` | Use templates for ADRs, Task Briefs, Daily Handoffs, Bug Evidence, Gate Receipts. |

---

## 2. Anti-Duplication & Context Hygiene Rules

### 2.1 NotebookLM / Long-Context Ingestion Rule
- **Never upload both** the modular files (`01_`–`05_`) **and** `07_Templates_and_Exports/MASTER_REFERENCE.md` into the same NotebookLM notebook or RAG index. Choose **either**:
  - **Mode A (Modular Deep Study):** Upload `01_Governance_and_Vision/`, `02_Game_Design/`, `03_Technical_Architecture/`, and `04_Art_and_Audio/`.
  - **Mode B (Compact Single-Book Reference):** Upload `00_MASTER_GDD.md` + `05_Production_Plan/00_MASTER_PLAN.md` + `07_Templates_and_Exports/MASTER_REFERENCE.md`.

### 2.2 Coding Agent Context Budget (`<= 4` Docs Per Sprint Turn)
When executing any sprint `S001–S072` with an AI coding agent, keep the active context window razor-sharp:
1. **Constitution (`1` doc):** `01_Governance_and_Vision/01_Decisions_and_Scope.md` (or `AGENTS.md` generated from `templates/02_AGENTS_Template.md`).
2. **Active Sprint Blueprint (`1` doc):** `05_Production_Plan/sprints/S0xx_*.md`.
3. **Direct Subsystem Specs (`1–2` docs):** e.g., for `S023` (Lag Compensation), load only `03_Technical_Architecture/03_Coop_Netcode_Architecture.md` and `03_Technical_Architecture/02_Data_Identifiers_and_Commands.md`.
4. **Target Source Files:** Only the exact C# files listed in the sprint's *Target Files* table.

---

## 3. Documentation Maintenance & Synchronization Workflow

```mermaid
flowchart LR
    CodeChange["Code / Balance / Gate Change"] --> SyncCheck{"Touches Balance,<br/>ADR, or Gate?"}
    SyncCheck -->|Balance| UpdateBal["Update BalanceCatalog.cs<br/>+ 14_Balance_Catalog_BL_CZ.md<br/>+ ComputeChecksum() test"]
    SyncCheck -->|Gate/Sprint| UpdateRec["Write 06_Implementation_Records/S0xx/<br/>+ Update 00_MASTER_PLAN.md status"]
    SyncCheck -->|Architecture| UpdateArch["Update 03_Technical_Architecture/<br/>+ 01_Decisions_and_Scope.md"]
    UpdateBal --> Manifest["Regenerate MANIFEST.md<br/>& PACKAGE_QA.md"]
    UpdateRec --> Manifest
    UpdateArch --> Manifest
```

### 3.1 Quarterly / Phase-Gate Audit Checklist
At every Phase Gate (`G0–G6`):
1. Verify all `status:` and `implementation_status:` YAML frontmatter fields reflect empirical reality (`REQ-GOV-001`).
2. Confirm `03_Requirements_Traceability.md` has zero orphaned `REQ-*` IDs.
3. Confirm `07_Templates_and_Exports/MANIFEST.md` matches the exact file count and byte/line inventory of `Docs/`.
4. Confirm zero broken internal Markdown relative links across all folders.

---

## 4. Document Lifecycle, Versioning & Deprecation Policy

### 4.1 Semantic Versioning for Documentation (`MAJOR.MINOR.PATCH`)
- **`MAJOR` (`v4.0.0`):** Structural expansion (e.g., upgrading from 12 coarse sprints to 72 production-level micro-sprints and 300–450+ line engineering specs).
- **`MINOR` (`v4.x.0`):** Phase-gate updates (`G0`→`G6`) adding completed implementation records, new weapon/map blueprints, or approved ADR amendments.
- **`PATCH` (`v4.0.x`):** Typo corrections, link repairs, checksum updates after minor balance tweaks, or manifest refreshes.

### 4.2 Authoritative Document Ownership & Update Triggers

| Document Group | Primary Owner | Update Trigger | Required Cross-Check |
|---|---|---|---|
| `01_Governance_and_Vision/` | Project Owner / Tech Lead | Approved DCR (`08_Decision_Change_Template`) or Gate Sign-Off | Verify `03_Requirements_Traceability.md` |
| `02_Game_Design/` | Game Designer / Systems Lead | Any change to `BalanceCatalog.cs`, weapon stats, AI behavior, or map layout | Sync `14_Balance_Catalog_BL_CZ.md` + `ComputeChecksum()` |
| `03_Technical_Architecture/` | Principal Engineer | Assembly change, RPC schema change, packet layout change, or perf budget shift | Run `cz-s001` & `cz-s002` static audits |
| `04_Art_and_Audio/` | Art/Audio Lead | Material/shader rule update, `S043` POLYGON import, or Audio bus rebalance | Run URP verification audit (`0` pink pixels) |
| `05_Production_Plan/` | Producer / Project Owner | Sprint completion, velocity shift, or blocker escalation | Update `00_MASTER_PLAN.md` + `01_SPRINT_INDEX.md` |
| `06_Implementation_Records/` | Executing Engineer / Agent | Sprint closure or Gate audit | Append-only; never rewrite past empirical failures |
| `07_Templates_and_Exports/` | Build/Docs Automation | Any file added/removed in `Docs/` | Regenerate `MANIFEST.md` & `PACKAGE_QA.md` |

---

## 5. AI Prompting & Retrieval Playbooks

### 5.1 Playbook A — Starting a New Sprint (`S001–S072`)
When initializing a coding session for sprint `S023` (*Host LagCompensationBuffer & Hitbox Ring Buffer*), supply the agent with this exact minimal context bundle:
1. `Docs/01_Governance_and_Vision/06_Agent_Execution_Runbook.md`
2. `Docs/05_Production_Plan/sprints/S023_Host_LagCompensation_and_Hitbox_History.md`
3. `Docs/03_Technical_Architecture/03_Coop_Netcode_Architecture.md`
4. Existing C# source: `Assets/LastSignal/Scripts/CoopZombies/Domain/LagCompensationBuffer.cs` + `LagCompensationBufferTests.cs`.

### 5.2 Playbook B — Auditing Balance Changes (`REQ-GOV-002`)
When tuning any wave, weapon, zombie, or perk number:
1. Load `Docs/02_Game_Design/14_Balance_Catalog_BL_CZ.md` and `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`.
2. Apply numerical edits identically in both files.
3. Run `dotnet test` to verify DPS curves, economy caps, and `ComputeChecksum()` stability.
4. Log the balance rationale in `Docs/06_Implementation_Records/S0xx_*/`.

### 5.3 Playbook C — Preparing a Gate Review (`G0`–`G6`)
1. Load `Docs/05_Production_Plan/management/04_QA_Gates_G0_to_G6.md` and `Docs/07_Templates_and_Exports/templates/07_Phase_Gate_Template.md`.
2. Collect Bucket A (static audits + `.NET 9`), Bucket B (Unity TestRunner), Bucket C (MPPM), and Bucket D (Windows Soak) logs.
3. Confirm `0` open `S0` defects (`REQ-QA-001`).
4. Commit signed Gate Receipt under `Docs/06_Implementation_Records/`.

---

## 6. Automated Documentation QA Checks (`PACKAGE_QA.md`)

Before zipping or distributing any `Docs/` snapshot, the automated package verifier validates:
1. **Zero Broken Relative Links:** Every relative Markdown link resolves to an existing file on disk.
2. **Zero Placeholder Tokens:** Zero occurrences of unfilled template placeholders or stub markers inside normative specs.
3. **Zero OS Junk Files:** Zero `.DS_Store`, `._*`, or `__MACOSX/` entries inside the archive.
4. **Line-Depth Compliance:** Core design, architecture, art, phase, and sprint specifications meet production depth standards (`>= 300` lines for specs and sprint blueprints).
5. **Manifest Parity:** `07_Templates_and_Exports/MANIFEST.md` lists 100% of files with accurate line counts and byte sizes.
---

## Deep Engineering Implementation Appendix (`05_Knowledge_Base_Guide`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/05_Knowledge_Base_Guide.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `05_Knowledge_Base_Guide` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `05_Knowledge_Base_Guide` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `05_Knowledge_Base_Guide` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `05_Knowledge_Base_Guide`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `05_Knowledge_Base_Guide`:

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
