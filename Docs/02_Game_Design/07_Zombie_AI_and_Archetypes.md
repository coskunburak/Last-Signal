---
doc_id: LS-DOC-11
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: MODULAR_HYBRID_AI_V4
implementation_status: MODULAR_RUNTIME / BRIDGE_S013_S016 / REMOTE_INTERP_S025
traceability: [REQ-AI-001, REQ-AI-002, REQ-AI-003, REQ-AI-004, REQ-CMB-002]
target_sprints: [S013, S014, S015, S016, S025]
---

# Host-Only Zombie AI, Six Infected Archetypes & Fair Horde Arbitration

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Defines the Host-authoritative NavMesh AI architecture (`REQ-AI-001`), full behavioral blueprints for all 6 infected archetypes (`Shambler`, `Runner`, `Howler`, `ArmoredRiot`, `Stalker`, `SignalHusk`), and the four fair-kiting rules (`0.25s` attack token, `>45m/12s` stranded re-queue, `8m` frustum spawn guard, and `Noise Decoy` attraction).

---

## 1. Host-Only Simulation vs. Client Interpolation (`REQ-AI-001`)

Running 40 `NavMeshAgent` instances on every client causes path divergence, wasted CPU, and teleporting zombies. Project: Last Signal enforces strict **Host-Only AI Execution**:
- **Host (`IsServer == true`):** Runs `NavMeshAgent`, target selection, exterior window barricade tearing (`1.8 s / plank`), `0.25 s` attack token arbitration, *Howler* `15 m` speed-buff aura, and `GameplayNoiseSystem` decoy sensing.
- **Remote Clients (`1–3`):** Strip/disable `NavMeshAgent` and AI state machines on `OnNetworkSpawn()`. Zombies are pure interpolated puppet rigs driven by `12 B` per-zombie entries in the `30 Hz` `CoopSnapshotCodec` (`entityId`, quantized `XYZ`, `yaw`, `arch+animState`, `dismemberMask`, `hpRatio`).

### 1.1 Host Zombie Finite State Machine (`CoopZombieAgent`)
```mermaid
stateDiagram-v2
    [*] --> SpawningOutside: "Selected by CoopSpawnNodeSelector (>8m off-frustum)"
    SpawningOutside --> ApproachWindow: "Navigate to Exterior Barricade"
    ApproachWindow --> TearBarricade: "Planks > 0 (1.8s / plank)"
    TearBarricade --> VaultWindow: "Planks == 0"
    ApproachWindow --> VaultWindow: "Planks == 0"
    VaultWindow --> ChaseTarget: "HasEnteredArena = true"
    ChaseTarget --> InvestigateDecoy: "Noise Decoy within 18m (!Boss)"
    InvestigateDecoy --> ChaseTarget: "Decoy Expired / Destroyed"
    ChaseTarget --> AttackSwing: "In Melee Range & AttackToken Granted (0.25s)"
    AttackSwing --> ChaseTarget: "Swing Complete"
    ChaseTarget --> CrawlerChase: "Leg Severed (0.85 m/s)"
    ChaseTarget --> RequeueStranded: ">45m or Stuck >12s (Preserve HP)"
    ChaseTarget --> Dead: "HP <= 0"
```

---

## 2. Six Infected Archetypes — Detailed Combat & Counterplay Profiles (`BL-CZ-AI`)

| Archetype | First Wave | HP Mult | Speed (`m/s`) | Damage | Bleed % | Kill `SP` | Salvage Drop | Silhouette & Counterplay |
|---|---:|---:|---:|---:|---:|---:|---|---|
| **1. `Shambler`** | `W1` | `1.00x` | `1.8` (`2.6` W4+ mix) | `25` | `0%` | `+60` | `20% (+10)` | Classic horde backbone; tears window planks (`1.8s`). Counter: Headshot chains or deliberate leg-break into **Crawler**. |
| **2. `Runner`** | `W3` | `0.75x` | `5.8` | `20` | `15%` | `+70` | `25% (+10)` | Hunched sprinter; vaults low cover, cuts inside kiting rings. Counter: Loud panting audio cue (`Priority Voice Bus`) + `CryoSlow` / shotgun. |
| **3. `Howler`** | `W5` | `1.10x` | `3.2` | `25` | `5%` | `+90` | `35% (+15)` | Glowing amber throat; stops at `18 m` LOS for **`1.2 s` telegraphed scream** granting **`+25%` speed** to zombies within `15 m` for `8 s`. Counter: Head is stationary during telegraph — instant `MK14` / `357` Head-Pop cancels buff. |
| **4. `ArmoredRiot`** | `W7` | `1.80x` | `2.6` | `35` | `10%` | `+110` | `50% (+20)` | Tactical helmet & riot vest reduce torso damage by **`60%`** (grey ricochet hitmarker). Counter: `ArmorShred` mod, `HollowPoint`, visor gaps, or exposed legs. |
| **5. `Stalker`** | `W5,10,15..` *(Blackout)* | `0.85x` | `6.1` | `30` | `20%` | `+80` | `25% (+10)` + W-End `+100` | Low-profile flanker spawning in Blackout fog; cyan eye glint reacts to player flashlights; uses `ZombieAuditoryMemory` to ambush reloaders. |
| **6. `SignalHusk` (Boss)** | `W10, 15, 20` & Exfil | **`8.50x`** | `3.5` (Charge `7.0`) | `55` | `25%` | `+500` | **`100% (+75)`** | Hulking radio-fused juggernaut with **`1.1 s` telegraphed charge** and **`4.5 m` ground shockwave** (`35` dmg + knockback). Counter: Bait charge into wall for `2.5 s` stun, burst glowing **`3.0x` back/shoulder nodules**. |

---

## 3. Four Fair-Horde & Anti-Cheese Rules (`REQ-AI-002` – `REQ-AI-004`)

1. **Anti-Stacking `0.25 s` Attack Token (`REQ-AI-002`):** `ZombieAttackTokenArbitrator` maintains a per-player cooldown (`0.25 s`). Only ONE zombie may land a melee hit on a given player per `0.25 s` window, preventing unfair simultaneous 4-zombie frame-1 instakills while still punishing getting cornered.
2. **Stranded Zombie Re-Queue (`REQ-AI-003`):** Every `2.0 s`, Host checks distance to nearest living player and displacement over the past `12.0 s`. If a zombie is `> 45.0 m` away or stuck (`< 0.4 m` movement in `12.0 s`), Host calls `WaveDirectorDomain.RequeueStrandedZombie(entityId, currentHp)` — despawning it and re-spawning it at the nearest active exterior window with its **exact remaining HP preserved** (prevents free-heal cheese and wave-end softlocks).
3. **Off-Frustum `8 m` Spawn Guard (`REQ-AI-004`):** `CoopSpawnNodeSelector` filters out any spawn node within `8.0 m` of a player OR inside any player's forward `70°` view cone within `18.0 m` with unobstructed LOS.
4. **Time-Sliced AI Updates (`REQ-PERF-003`):** Target re-evaluation and path recalculation run staggered across `4` buckets (`10` zombies per bucket @ `10 Hz` = `<= 2.5 ms` Host CPU for `40` active zombies).

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum ZombieAnimState : byte
    {
        Idle = 0, Walk = 1, Run = 2, Attack = 3,
        Stagger = 4, Crawl = 5, TearBarricade = 6,
        SpecialTelegraph = 7, Dead = 8
    }

    public sealed class ZombieAttackTokenArbitrator
    {
        private readonly float[] _nextAllowedHitTime = new float[4]; // Per PlayerSlot 0..3
        public const float PerPlayerHitCooldownSeconds = 0.25f;

        public bool TryAcquireAttackToken(int playerSlot, float currentTime)
        {
            if (playerSlot < 0 || playerSlot >= 4) return false;
            if (currentTime < _nextAllowedHitTime[playerSlot]) return false;
            _nextAllowedHitTime[playerSlot] = currentTime + PerPlayerHitCooldownSeconds;
            return true;
        }
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `WaveDirectorDomain.cs / BalanceCatalog.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopZombieAgent.cs / ZombieAttackTokenArbitrator.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `ZombieController / ZombieNavigation / ZombieHealth / ZombieDismemberment / ZombieAuditoryMemory` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopZombieFairHordePlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### 40-Zombie `30 Hz` Snapshot Interpolation (`S025`)
- Each active zombie packs into `12 bytes` inside `CoopSnapshotCodec`:
  `entityId (2B)` + `posX/Y/Z (6B)` + `yaw (1B)` + `meta[4-bit arch, 4-bit anim] (1B)` + `dismemberMask (1B)` + `hpRatioByte (1B)`.
- Remote clients maintain a `100 ms` interpolation buffer (`3` snapshots) to smooth `30 Hz` ticks into `60–144 FPS` silky locomotion without jitter.
- `DismemberMask` bit changes (`Bit0:Head`, `Bit1:LArm`, `Bit2:RArm`, `Bit3:LLeg`, `Bit4:RLeg`) trigger immediate client-side `OpenFracture` mesh swap + `Free Blood VFX` (unless `Reduced Gore` is enabled).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-AI-01` | `AttackTokenCooldown` | `0.25 s` | Per-player anti-multihit (`REQ-AI-002`) |
| `BL-CZ-AI-02` | `StrandedDistance / StuckTime` | `45.0 m / 12.0 s` | Re-queues with HP intact (`REQ-AI-003`) |
| `BL-CZ-AI-03` | `SpawnMinDistance / FrustumGuard` | `8.0 m / 18.0 m` | Never pops in front of camera (`REQ-AI-004`) |
| `BL-CZ-AI-04` | `BarricadeTearTime` | `1.80 s / plank` | `10.8 s` to clear full `6/6` window |
| `BL-CZ-AI-05` | `HowlerTelegraph / Radius / Buff` | `1.2 s / 15.0 m / +25%` | Buff lasts `8.0 s` |
| `BL-CZ-AI-06` | `ArmoredRiotTorsoReduction` | `60%` (`0.40x` dmg) | Bypassed by `ArmorShred` or headshot |
| `BL-CZ-AI-07` | `SignalHuskCharge / Shockwave / Nodule` | `1.1s / 4.5m / 3.0x` | Boss wall-slam stun = `2.5 s` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **All players stand on an unnavigable crate/exploit spot** | If `NavMeshPathStatus.PathPartial` persists `> 3.0 s` for all zombies, zombies switch to ranged debris throw (`15` dmg) or climb/vault off-mesh link so AFK cheese spots are impossible. |
| **Target player enters Downed state mid-chase** | Zombies immediately drop threat weight on Downed players (`0.05x`) and re-target nearest standing player within `0.5 s`. |
| **Howler killed mid-scream at `1.1 s`** | Buff NEVER applies; scream audio cuts off abruptly with wet gurgle cue. |
| **40 zombies crowding a single `4.5 m` doorway** | Dynamic `NavMeshAgent.avoidancePriority` staggered `30..70` prevents gridlock deadlock. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Priority Voice Bus (`REQ-ART-003`):** Threat vocalizations (*Runner* hyper-breathing, *Howler* `1.2 s` inhale/scream, *SignalHusk* hydraulic charge roar) sit on Priority Channel `1`, ducking ambient wind/rain and never culled by player gunfire.
- **Directional Subtitles (`REQ-UI-001`):** Optional accessibility HUD tags (`[HOWLER SCREAM -> RIGHT]`, `[SIGNAL HUSK CHARGE]`) for deaf/hard-of-hearing players.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `AI-T01` | Bucket A | `WaveDirectorDomainTests`: Re-queue zombie at `42/100 HP` | Respawned zombie retains exact `42 HP` (`REQ-AI-003`) |
| `AI-T02` | Bucket B | PlayMode: Surround stationary player with 15 `Shamblers` for `2.0 s` | Max hits landed `<= 8` (`0.25 s` token enforced, `REQ-AI-002`) |
| `AI-T03` | Bucket B | PlayMode: Spawn 100 waves while spinning camera `360°` | `0` spawns within `8 m` inside view frustum (`REQ-AI-004`) |
| `AI-T04` | Bucket C | MPPM 4P: Inspect remote client zombie hierarchy | `0` active `NavMeshAgent` components on clients (`REQ-AI-001`) |
| `AI-T05` | Bucket D | Windows Profiler: Host CPU time with `40` active zombies | AI + NavMesh CPU `<= 2.5 ms` (`REQ-PERF-003`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`07_Zombie_AI_and_Archetypes`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/07_Zombie_AI_and_Archetypes.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `07_Zombie_AI_and_Archetypes` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `07_Zombie_AI_and_Archetypes` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `07_Zombie_AI_and_Archetypes` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `07_Zombie_AI_and_Archetypes`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `07_Zombie_AI_and_Archetypes`:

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
