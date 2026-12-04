---
doc_id: LS-DOC-29
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: CONFIRMED_STANDARDS_V4
---

# Engineering Glossary, Coding Standards & Naming Conventions (v4.0)

> **Purpose:** Establishes the authoritative vocabulary, C# coding standards, Unity asset naming conventions, Git commit discipline, and serialization rules enforced across all **72 Sprints (`S001–S072`)**.

---

## 1. Domain & Gameplay Glossary

| Term | Exact Production Definition | Authoritative Code / Doc |
|---|---|---|
| **Signal Points (`SP`)** | Primary ephemeral match currency earned from hits (`+10`), kills (`+60–500`), barricade repairs (`+15`, cap `150/wave`), and revives (`+150`). | `CoopEconomyEscrow.cs` |
| **Salvage** | Secondary ephemeral crafting resource dropped by zombies (`%20–%100`, `+10–75`) and Blackout waves (`+100`). Spent on Overclock, Ammo Mods, Armor Plates, Tactical gear, and Solo Self-Revive. | `CoopEconomyEscrow.cs` |
| **CoopOverclockBench** | Powered station upgrading firearms through Tier I (`1.75x`), Tier II (`2.50x`), and Tier III (`3.50x`), and socketing 4 Signal Ammo Mods (`Incendiary`, `CryoSlow`, `ArcChain`, `ArmorShred`). | `CoopInteractables.cs` |
| **Crawler** | A zombie whose leg durability (`45%` of total HP) was severed via `OpenFracture` (`ZombieDismemberment`), dropping movement speed to `0.85 m/s` for tactical wave pacing. | `LS-DOC-10`, `LS-DOC-11` |
| **Blackout Wave** | Every 5th wave (`CurrentWave % 5 == 0`): arena floodlights dim/flicker, fog thickens, flanking *Stalkers* attack, and clearing grants squad-wide **Max Ammo** + `+100 Salvage`. | `WaveDirectorDomain.cs` |
| **Signal Husk** | Heavy Boss archetype spawning on Waves `10, 15, 20` and Exfil (`8.50x` HP, `1.1s` telegraphed charge, `4.5 m` shockwave, `3.0x` back-nodule weakpoints). | `BalanceCatalog.cs` |
| **Exfil Siege** | Optional `90s` high-intensity extraction defense unlocked at Wave `15+` after completing the 3-Step Guided Relay Quest; yields `VictoryExfil` upon clearance. | `LS-DOC-16` |
| **Asset-Free-First (`G3`)** | Strict engineering policy completing all gameplay, AI, 4P NGO netcode, Steam P2P, UI, and Maps 1–2 graybox (`S001–S042`) with `0` paid POLYGON packs before unlocking `P04`. | `ADR-012` |
| **CoopPolygonThemeCatalog** | Central `ScriptableObject` (`Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`) mapping domain IDs to visual prefabs for zero-code graybox→POLYGON swapping in `S043–S046`. | `CoopPolygonThemeCatalog.cs` |
| **MPPM** | Unity 6 *Multiplayer Play Mode* allowing simultaneous Host + 1–3 virtual client clones inside one Unity Editor instance. | `LS-DOC-22` |
| **CSP** | *Client-Side Prediction*: instant local movement simulation on remote clients reconciled smoothly against authoritative Host tick snapshots. | `LS-DOC-25` |
| **Priority Voice Bus** | Audio ducking hierarchy in `ProductionAudio` ensuring player gunfire and weather never mask spatial threat cues (*Runner* breathing, *Howler* scream, *Signal Husk* charge). | `LS-DOC-19` |

---

## 2. C# Engineering & Assembly Standards

### 2.1 Assembly Definition (`.asmdef`) Boundary Rules
- **`LastSignal.CoopZombies.Domain.asmdef`**:
  - MUST keep `"noEngineReferences": true` and `"references": []`.
  - Allowed namespaces: `System`, `System.Collections.Generic`, `System.Security.Cryptography`, `System.Text`, `System.IO` (only inside `MetaProfileStore`).
  - Forbidden: `UnityEngine.*`, `Unity.Netcode.*`, `UnityEditor.*`, `LastSignal.Runtime.*`.
  - Use `struct` / `readonly struct` for all network packets, commands, and hitbox frames to enforce zero heap allocations.
- **`LastSignal.CoopZombies.Runtime.asmdef`**:
  - Orchestrates Unity lifecycle (`MonoBehaviour` / `NetworkBehaviour` behind `#if LS_HAS_NGO`), binds `Domain` to `LastSignal.Runtime` via narrow adapter interfaces (`ICoopWeaponDriver`, `ICoopZombieDriver`, `ICoopNetworkTransport`).
- **`LastSignal.Runtime.asmdef`**:
  - Holds the `91` modular URP scripts (`AI`, `Audio`, `Character`, `Combat`, `Input`, `Interaction`, `Noise`, `Player`, `Rendering`, `VFX`). Never imports `LastSignal.CoopZombies.Runtime` (prevents circular dependency).

### 2.2 Zero-Allocation Hot-Path Rules (`REQ-PERF-003`)
Inside `Update()`, `FixedUpdate()`, `NetworkTick()`, and `CoopSnapshotCodec.Encode/Decode`:
1. **Zero LINQ (`System.Linq`)** in per-frame or per-tick loops.
2. **Zero `Physics.RaycastAll` / `OverlapSphere`** — always use `Physics.RaycastNonAlloc` and `Physics.OverlapSphereNonAlloc` with pre-allocated static/field arrays.
3. **Zero `new` collections, closures, or string concatenations** (`string.Format`, `$""`) inside combat/HUD ticks; use `StringBuilder` or dirty-flag cached strings for HUD text updates.
4. **Zero `GetComponent<T>()`** in hot loops; cache all component references in `Awake()` or via serialized inspector fields.
5. **Deterministic Object Pooling** for bullet casings, muzzle flashes, tracers, blood VFX, blood decals (`max 64` FIFO), and `OpenFracture` severed limbs (`max 24` FIFO).

### 2.3 Naming Conventions

| Artifact Type | Convention | Concrete Project Example |
|---|---|---|
| **Namespaces** | `LastSignal.<Layer>.<Subdomain>` | `LastSignal.CoopZombies.Domain`, `LastSignal.Runtime.Combat` |
| **Interfaces** | `I` + PascalCase | `ICoopNetworkTransport`, `ICoopWeaponDriver`, `IDamageable` |
| **Private Fields** | `_camelCase` | `_activeSlotIndex`, `_lagCompBuffer`, `_pendingCommands` |
| **Constants / Static Readonly** | `PascalCase` | `MaxActiveCap`, `BarricadeWaveSpCap`, `SwarmGraceDistance` |
| **Weapon IDs** | `wpn_<short>_<caliber/type>` | `wpn_m9_9mm`, `wpn_ar556_carbine`, `wpn_arc_disruptor` |
| **Scenes** | `CZ_Arena_<MapName>.unity` | `CZ_Arena_AshCreek.unity`, `CZ_Arena_PineRidgeMill.unity` |
| **Prefabs** | `PF_<Category>_<Name>.prefab` | `PF_Zombie_ArmoredRiot.prefab`, `PF_Station_OverclockBench.prefab` |
| **ScriptableObjects** | `SO_<Domain>_<Name>.asset` or `Coop*Catalog.asset` | `CoopPolygonThemeCatalog.asset`, `SO_Weapon_AR556.asset` |
| **Materials** | `MAT_<Theme>_<Surface>.mat` | `MAT_Night_WetAsphalt.mat`, `MAT_Power_CyanEmissive.mat` |
| **Sprint Docs** | `S<001..072>_<Short_Title>.md` | `S019_NGO_Package_Install_and_Bootstrap.md` |

---

## 3. Git, Branching & Commit Discipline

- **Branch Naming:** `feat/s019-ngo-bootstrap`, `fix/s028-revive-perk-decay`, `perf/s052-urp-gpu-resident`, `docs/v4-production-plan`.
- **Commit Format (Conventional Commits):**
  - `feat(s006): wire 5-stage interruptible reload to CoopWeaponLoadout`
  - `fix(s026): reject duplicate CommandId in CoopEconomyEscrow RPC`
  - `test(s023): add 200ms clamp assertion to LagCompensationBufferTests`
  - `chore(audit): verify cz-s001 and cz-s002 static-audit green`
- **`.meta` File Integrity Rule:** Every added, moved, or deleted asset in `Assets/` MUST include its corresponding `.meta` file in the same commit. Orphan `.meta` files fail `cz-s001-verify.py`.
- **Vendor Immutability Rule:** `Assets/ThirdParty/` is read-only for custom code. Never place `.cs` scripts inside `Assets/ThirdParty/`.

---

## 4. Deep C# Implementation Standards & Patterns

### 4.1 Deterministic Struct Serialization Pattern (`NetcodeProtocol.cs`)
All high-frequency network payloads MUST use explicit little-endian byte packing without reflection, boxing, or `BinaryFormatter`:

```csharp
// Example compliant zero-alloc quantization helper in LastSignal.CoopZombies.Domain
public readonly struct QuantizedPosition16
{
    public readonly short X;
    public readonly short Y;
    public readonly short Z;

    // Range: [-160m, +160m] -> Precision: 320 / 65534 ~= 0.00488 meters (~4.9 mm)
    private const float MaxArenaExtentMeters = 160.0f;
    private const float ScaleToShort = 32767.0f / MaxArenaExtentMeters;
    private const float ScaleToMeters = MaxArenaExtentMeters / 32767.0f;

    public QuantizedPosition16(float x, float y, float z)
    {
        X = Quantize(x);
        Y = Quantize(y);
        Z = Quantize(z);
    }

    private static short Quantize(float value)
    {
        float clamped = value < -MaxArenaExtentMeters ? -MaxArenaExtentMeters
                      : (value > MaxArenaExtentMeters ? MaxArenaExtentMeters : value);
        return (short)System.MathF.Round(clamped * ScaleToShort);
    }

    public void Dequantize(out float x, out float y, out float z)
    {
        x = X * ScaleToMeters;
        y = Y * ScaleToMeters;
        z = Z * ScaleToMeters;
    }
}
```

### 4.2 Idempotent Command Pattern (`CoopEconomyEscrow.cs`)
Every client-to-host mutation that spends `SP`, spends `Salvage`, opens a door, buys a perk, or rolls the Supply Box MUST carry a monotonically increasing `CommandId`:

```csharp
public readonly struct CommandId : System.IEquatable<CommandId>
{
    public readonly int PlayerSlot;   // 0..3
    public readonly long Sequence;    // Strictly monotonic per player per match

    public CommandId(int playerSlot, long sequence)
    {
        PlayerSlot = playerSlot;
        Sequence = sequence;
    }

    public bool Equals(CommandId other) => PlayerSlot == other.PlayerSlot && Sequence == other.Sequence;
    public override bool Equals(object obj) => obj is CommandId other && Equals(other);
    public override int GetHashCode() => System.HashCode.Combine(PlayerSlot, Sequence);
}
```

### 4.3 Conditional Netcode Compilation (`LS_HAS_NGO`)
To guarantee the project compiles cleanly both before and after `com.unity.netcode.gameobjects` is installed (and inside offline tools), all Unity NGO references in `LastSignal.CoopZombies.Runtime` are isolated behind `#if LS_HAS_NGO`:
- When `LS_HAS_NGO` is **undefined** (`S001–S018`): `LocalLoopbackTransportAdapter` compiles cleanly; `NgoTransportAdapter` exposes a clean stub.
- When `LS_HAS_NGO` is **defined** (`S019–S072`, automatically via `versionDefines` in `.asmdef` for `com.unity.netcode.gameobjects >= 2.0.0`): full `NetworkManager`, `NetworkBehaviour`, `CustomMessagingManager`, and `[Rpc]` dispatchers activate seamlessly.

### 4.4 Unity Scene & Prefab Hierarchy Standard
Every arena scene (`CZ_Arena_*.unity`) follows an identical root GameObject hierarchy so Editor audits and scripts never rely on fragile `GameObject.Find` strings:

```text
CZ_Arena_<MapName>
├── 00_Systems/
│   ├── CoopZombieMatchController
│   ├── CoopNetworkBootstrap (NetworkManager + Transport)
│   ├── CoopWaveSpawnDirector
│   ├── CoopAudioDirector (ProductionAudio + PriorityVoiceBus)
│   └── CoopLightingController (Night / PowerOn / Blackout / Exfil)
├── 01_Geometry_Static/          [Static Occluder + Occludee + NavMesh Walkable]
│   ├── Zone0_StartOutpost/
│   ├── Zone1_<WingA>/
│   ├── Zone2_<WingB>/
│   ├── Zone3_PowerCourtyard/
│   ├── Zone4_RelayAndExfil/
│   └── Zone5_Sublevel/
├── 02_Interactables/
│   ├── ZoneDoors/               [CoopZoneDoorInteractable]
│   ├── WindowBarricades/        [CoopBarricadeInteractable x18..24]
│   ├── WallBuys/                [CoopWallBuyInteractable]
│   ├── PowerGenerator/          [CoopPowerGeneratorInteractable]
│   ├── PerkMachines/            [CoopPerkMachineInteractable x6]
│   ├── OverclockBench/          [CoopOverclockBenchInteractable]
│   ├── SupplyBoxAnchors/        [CoopSupplyBoxInteractable + Relocation Nodes]
│   ├── RelayNodes/              [CoopRelayNodeInteractable x3]
│   ├── ExfilRadio/              [CoopExfilRadioInteractable]
│   └── ArenaTraps/              [CoopTrapInteractable x2..3]
├── 03_Navigation_and_Spawns/
│   ├── NavMeshSurface_Arena
│   ├── PlayerSpawnPoints/       [4x Transform]
│   └── ZombieSpawnNodes/        [Tagged by ZoneId + Exterior Window]
├── 04_Lighting_and_Volumes/
│   ├── GlobalVolume_ColdNight
│   ├── MoonDirectionalLight
│   └── PowerFloodlights/        [Toggled on PowerOnline]
└── 05_UI_and_HUD/
    └── CoopZombiesHudCanvas
```

### 4.5 Documentation Formatting Standard
- Every `.md` file starts with YAML frontmatter (`doc_id`, `project`, `version`, `date`, `language`, `status`, `traceability`).
- All formulas use LaTeX math (`$...$` inline, `$$...$$` display).
- All state machines and architecture flows use valid **Mermaid** diagrams (`stateDiagram-v2`, `flowchart TD/LR`, `sequenceDiagram`) with quoted labels whenever parentheses, brackets, or colons appear.
- Every numeric parameter references its `BL-CZ-*` catalog ID or `BalanceCatalog.cs` constant.
---

## Deep Engineering Implementation Appendix (`04_Glossary_and_Standards`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/04_Glossary_and_Standards.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `04_Glossary_and_Standards` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `04_Glossary_and_Standards` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `04_Glossary_and_Standards` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `04_Glossary_and_Standards`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `04_Glossary_and_Standards`:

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
