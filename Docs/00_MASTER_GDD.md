---
doc_id: LS-MASTER-GDD
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: AUTHORITATIVE_MASTER_GDD_V4
---

# Project: Last Signal — Production Master Game Design Document (`v4.0.0`)

> **Unified Design & Systems Bible** for **Project: Last Signal** (1–4 Player Co-op Tactical Round-Based Zombie Survival · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System ONLY · Unity NGO `2.x` + Steam P2P · 7 Phases / 72 Production Sprints).

## Table of Contents
1. Chapter 1 — Governance, Scope & Locked Decisions
2. Chapter 2 — Product Vision & Core Gameplay Loops
3. Chapter 3 — Player Input, Kiting Movement & CSP
4. Chapter 4 — Arena Interactables & Conflict Priority
5. Chapter 5 — 2-Slot Weapon Loadout & Tactical Equipment
6. Chapter 6 — Dual-Currency Economy, Supply Box & Power-Ups
7. Chapter 7 — Health, Armor Plates, Bleeding & 45s Revive
8. Chapter 8 — Tactical Combat, 5-Stage Reload, Arsenal & Dismemberment
9. Chapter 9 — Host-Only Zombie AI & Six Infected Archetypes
10. Chapter 10 — Wave Director Mathematics & Pacing
11. Chapter 11 — Arena Map Topology & 3-Map Blueprints
12. Chapter 12 — Barricades, Power Grid & Six Field Perks
13. Chapter 13 — Cold Tactical Night Atmosphere & Lighting
14. Chapter 14 — Guided Relay Quest, Wave 15+ Exfil & Secret Easter Egg
15. Chapter 15 — Co-op UI/UX, Ping Wheel, Steam Lobby & Accessibility
16. Chapter 16 — Master Balance Catalog, Netcode & 72-Sprint Production Plan


---

# Chapter 1 — Governance, Scope & Locked Decisions

> *Source Specification:* `01_Governance_and_Vision/01_Decisions_and_Scope.md`

# Architecture Decision Records (`ADR-001..012`), Scope Boundaries & Locked Decisions (`D-001..D-008`)

> **Executive Contract:** **Project: Last Signal (v4.0 Production Specification)** is a **1–4 Player Co-op Tactical Round-Based Zombie Survival** game built on the classic *Call of Duty: Black Ops Zombies* arena architecture.
> **Engine & Toolchain Baseline:** **Unity `6000.5.0f1`** · **Universal Render Pipeline (`URP 17.5.0`)** · **Unity New Input System ONLY (`activeInputHandler: 1`)** · **Unity Netcode for GameObjects (`NGO 2.x`) + Steam P2P Relay** · **Pure C# Domain (`noEngineReferences: true`)**.
> **Evidence Discipline (`REQ-GOV-001`):** Design specifications, static audits (`.NET 9` `CzDomainVerify` `25/25 PASS`, `cz-s001` / `cz-s002` `PASS`), Unity Editor EditMode/PlayMode runs, Unity 6 MPPM 4-player sessions, and Windows DX11/DX12 standalone soak benchmarks are strictly segregated. No specification is ever marked `PASS` without empirical runtime evidence.

---

## 1. Product Identity & Hard Scope Contract (`ADR-008`, `ADR-009`, `ADR-012`)

### 1.1 Singular Product Focus
Project: Last Signal deliberately rejects genre sprawl. Every engineering hour across the **7-Phase, 72-Sprint (`S001–S072`), 3–6 Month** production schedule serves one tightly bounded player fantasy:
- **Closed, Single-Resident Tactical Arenas (`120×120 m` to `160×160 m`):** Hand-crafted kiting arenas (*Ash Creek Relay Station*, *Pine Ridge Logging Mill*, *Blackwater Quarantine Clinic*) with zero dead ends, interconnected loop corridors (`>= 4.5 m`), and open train courtyards (`10–14 m`).
- **Classic Round-Based Co-op Survival Loop:** Wall Buys, Mystery Supply Drop Box (`950 SP`), Window Barricades (`0–6` planks), Zone Doors (`750–2000 SP`), Facility Power Generator (`1500 SP`), 6 Field Perks, Signal Overclock Bench (`Tier I–III`), 4 Elemental Signal Ammo Mods, 5 Power-Up Drops, `45s` Downed/Revive with `15s + 10s` Perk Decay, Guided 3-Step Relay Quest, Wave `15+` `90s` Exfil Siege or Endless Mode, and a hidden Hardcore Easter Egg.
- **Tactile Combat Identity ("Last Signal DNA"):** 5-stage interruptible mechanical reload (`ReserveLocked → MagOut → MagIn → Chambered → Ready`), dual-raycast `0.45 m` swarm grace, `OpenFracture` physical limb dismemberment and deliberate **Crawler** creation (`0.85 m/s`), `CrowbarLowPoly` quick-melee (`V`), and Cold Tactical Night lighting contrasted by 4 player flashlights and Power-On cyan floodlights.

### 1.2 Verified Codebase Baseline (`2026-12-02`)
The production repository operates on a strict **118-script modular hybrid architecture** (`1.7 GB` total `Assets/` footprint; `Assets/LastSignal`: `43 MB`; `Assets/ThirdParty`: `1.6 GB`):

| Assembly / Layer | Active Scripts | Dependency Contract | Current Status |
|---|---:|---|---|
| `LastSignal.CoopZombies.Domain` | `9` | `"noEngineReferences": true`, `"references": []` | `IMPLEMENTED_DOMAIN` (`.NET 9` `25/25 PASS`) |
| `LastSignal.CoopZombies.Runtime` | `9` | References `Domain`, `Unity.InputSystem`, conditional `LS_HAS_NGO` | `S002_PROTOTYPED` / Expanding `S005–S030` |
| `LastSignal.CoopZombies.Editor` | `2` | Editor-only authoring menus & scene builders | `S002_ACTIVE` |
| `LastSignal.CoopZombies.Tests` | `7` (`25` tests) | EditMode + offline `.NET 9` `CzDomainVerify` | `25/25 PASS` (Offline) / Owner Editor Pending |
| `LastSignal.Runtime` (Modular Core) | `91` (`10` folders) | Pure `URP 17.5.0` AI, Combat, Character, Audio, Noise, VFX, Player, Rendering | `MODULAR_RUNTIME` (Bridged in `S005–S018`) |
| **Total Active Codebase** | **`118`** | Zero legacy `UnityEngine.Input.` / Zero Built-in RP | `STATIC_AUDIT_PASS` |

### 1.3 Asset-Free-First Economic Discipline (`ADR-012`)
A core risk in solo/indie 3D production is premature visual spending before multiplayer gameplay is proven. Project: Last Signal enforces a hard financial and architectural firewall:
1. **Zero Paid Assets During `P00–P03` (`S001–S042`):** Paid **Synty POLYGON** packs are **NOT purchased** until **Gate `G3` (Asset-Free Master Gate)** is passed at the end of `S042`.
2. **Existing Free/Low-Poly Core (`1.6 GB`):** Throughout `S001–S042`, all gameplay runs on `Assets/ThirdParty/` (`MRPoly`, `CrowbarLowPoly`, `Zombie_Survival_AssetPack_LowPoly`, `ZOMBİE ATTACK ANIMATION`, `NOX`, `FreeWeaponSFX_v1.1`, `ZombieHorrorPackageFree`, `Horror_Music_Pack`, `BloodDecals`, `Free Blood VFX`, `kenney_input-prompts_1.5`).
3. **Zero-Code Swap via `CoopPolygonThemeCatalog`:** All visual prefabs are indirection-bound via `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`. When POLYGON packs enter in **`S043` (`P04`)**, graybox and placeholder prefabs swap to final POLYGON art without altering domain logic, NavMesh topology, or netcode contracts.

---

## 2. Governance Authority Hierarchy & Requirement Rules

### 2.1 Requirement Status Vocabulary (`REQ-GOV-001`)
Every feature, system, and requirement in this documentation suite carries one exact implementation status tag:

| Status Tag | Strict Engineering Definition | Allowed to Claim `PASS`? |
|---|---|---|
| `IMPLEMENTED_DOMAIN` | Pure C# logic exists in `LastSignal.CoopZombies.Domain` and passes `.NET 9` unit tests. | Only for Domain layer; Runtime requires PlayMode/MPPM. |
| `MODULAR_RUNTIME` | Production-grade Unity script exists in `LastSignal.Runtime` (`91` scripts) awaiting Co-op adapter bridge. | No, until bridged and verified in Co-op arena. |
| `PROTOTYPED_S002` | Functional single-player prototype active in `CZ_Arena_AshCreek.unity` awaiting Owner Editor sign-off. | Pending `G0` Owner Unity sign-off. |
| `PLANNED (S0xx)` | Specified in GDD/Architecture and assigned to a concrete sprint in `05_Production_Plan/sprints/`. | No. |
| `VERIFIED_MPPM` | Passed 4-player Unity 6 Multiplayer Play Mode test under `100–150 ms` latency & `2%` packet loss. | Yes (Netcode layer). |
| `VERIFIED_WINDOWS_SOAK` | Passed Windows 10/11 DX11/DX12 standalone retail build profiling (`p95 <= 16.67 ms`) and soak. | Yes (Release layer). |
| `OUT_OF_SCOPE` | Explicitly banned from v1.0 to protect the 3–6 month schedule (`ADR-009`). | N/A (Rejected by Change Control). |

### 2.2 Synchronization Mandate (`REQ-GOV-002` & `REQ-GOV-003`)
- **`REQ-GOV-002` (Single Source of Balance Truth):** Any modification to weapon damage, reload duration, zombie HP/speed, wave scaling, perk price, or overclock multiplier MUST atomically update:
  1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  2. `Docs/02_Game_Design/14_Balance_Catalog_BL_CZ.md` (`BL-CZ-*`)
  3. `Docs/01_Governance_and_Vision/03_Requirements_Traceability.md`
  4. Regenerated SHA-256 `BalanceCatalog.ComputeChecksum()` test expectations.
- **`REQ-GOV-003` (Binding Scope Constitution):** No pull request, agent task brief, or experimental branch may introduce features violating `ADR-001..012` without a formal Decision Change Request (`templates/08_Decision_Change_Template.md`) approved by the Project Owner.

---

## 3. Comprehensive Architecture Decision Records (`ADR-001` – `ADR-012`)

### `ADR-001` — 1–4P Co-op First (Listen-Server Steam P2P) with Full 1P Solo Parity
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Dedicated server infrastructure imposes recurring monthly cloud costs and operational complexity unsuitable for an indie 1–4P PvE co-op launch. Simultaneously, solo play must feel first-class with zero network overhead.
- **Decision:** Adopt a **Host-Authoritative Listen-Server** model over **Steam Networking Sockets P2P Relay** (`2–4P`). In **1P Solo**, the exact same `ICoopNetworkTransport` interface binds to `LocalLoopbackTransportAdapter` with zero open sockets and full local `Time.timeScale = 0` Pause support (`REQ-VIS-001`).
- **Consequences:** Eliminates server hosting bills; requires strict Host-side `LagCompensationBuffer` (`<= 200 ms`), client-side prediction (`CSP`), and clean Host-drop XP preservation (`MetaProfileStore.FlushHostDropProgress`) instead of Host Migration.

### `ADR-002` — Unity `6000.5.0f1`, Single Pipeline `URP 17.5.0`, New Input System Only
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Mixed render pipelines (Built-in + URP) and dual input handlers cause shader stripping failures, pink materials, and erratic rebinding behavior.
- **Decision:** Lock strictly to **Unity `6000.5.0f1`**, **URP `17.5.0`** (`Forward+` desktop renderer with SRP Batcher & GPU Resident Drawer), and **New Input System ONLY (`activeInputHandler: 1`)**. Legacy `UnityEngine.Input.` API calls are forbidden and automatically rejected by `Tools/cz-s002-verify.py static-audit`.
- **Consequences:** Guarantees clean shader compilation (`0` shader errors, `0.0` pink pixel ratio in `urp_verification_audit.json`), native keyboard/gamepad rebinding, and deterministic input command serialization for CSP.

### `ADR-003` — Compact Hand-Crafted Single-Resident Arena Maps (`120–160 m`)
- **Status:** `CONFIRMED` · **Effective:** `S002`
- **Context:** Large open-world streaming maps dilute zombie density, shatter NavMesh reliability, and balloon lighting/art production time.
- **Decision:** Every map is a self-contained, single-resident Unity scene (`120×120 m` to `160×160 m`): *Ash Creek Relay Station* (`140×140 m`), *Pine Ridge Logging Mill* (`150×150 m`), and *Blackwater Quarantine Clinic* (`130×130 m`). Zero additive world streaming during matches.
- **Consequences:** Fast scene load times, deterministic baked NavMesh and Occlusion Culling, predictable `<= 150` draw call budgets, and tight kiting topology (`REQ-MAP-001`).

### `ADR-004` — First-Person Tactical Combat with Replicated 3P Remote Player Rigs
- **Status:** `CONFIRMED` · **Effective:** `S003`
- **Context:** Tactile gunplay requires dedicated first-person viewmodels, ADS alignment, and 5-stage reload animations, while co-op teammates must read each other's facing, flashlight cone, reload state, and revive posture.
- **Decision:** Local player renders dedicated FP arms/weapons (`FirstPersonWeaponGrip` + ArmIK) on a clean camera stack/layer; remote players (`1–3`) render full-body 3P low-poly rigs driven by quantized yaw/pitch/locomotion/anim flags from `CoopSnapshotCodec`.
- **Consequences:** Crisp zero-clipping weapon feel locally with low-bandwidth (`11 B/player`) remote replication.

### `ADR-005` — Classic 2-Slot Weapon Loadout & Dual Currency (`SP` + `Salvage`)
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S002`
- **Context:** Grid-based survival inventories pause combat flow and clash with wave-based zombie pacing.
- **Decision:** Lock player equipment to `CoopWeaponLoadout` (`MaxWeaponSlots = 2` firearms + 1 quick-melee `CrowbarLowPoly` + Tactical/Lethal slots + `4` base / `6` expanded Field Perks). Economy splits cleanly into **Signal Points (`SP`)** for map/perk/box progression and **Salvage** for Overclock, Ammo Mods, Armor, and Self-Revive.
- **Consequences:** Zero inventory-screen friction during active waves; deep tactical spending decisions between map expansion, perks, and weapon scaling.

### `ADR-006` — Last Signal Signature Mechanics (Barricades, Power, 5-Stage Reload, Gore, Relay)
- **Status:** `CONFIRMED` · **Effective:** `S001–S032`
- **Context:** To stand out from generic wave shooters, the game needs mechanical depth beyond bullet sponges.
- **Decision:** Standardize five signature pillars: (1) `0–6` plank window barricades (`+15 SP/plank`, `150 SP/wave` cap), (2) Facility Power Grid (`1500 SP`) shifting lighting and unlocking perks/overclock, (3) 5-stage interruptible reload, (4) `OpenFracture` limb severing and deliberate **Crawler** tactics, (5) 3-step Guided Relay Quest culminating in Wave `15+` `90s` Exfil Siege or Endless Mode.
- **Consequences:** Clear product differentiation against *CoD Zombies*, *Sker Ritual*, and *Killing Floor 2*.

### `ADR-007` — Ephemeral Match State vs. Atomic SHA-256 `MetaProfileStore`
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Context:** Match currency, opened doors, and bought perks must reset every session, while Account XP, Weapon Mastery, cosmetic unlocks, and Map Records must never corrupt on crash or host disconnect.
- **Decision:** Persist meta-progression exclusively via Pure C# `MetaProfileStore` using two-phase atomic writes (`.tmp` + SHA-256 checksum verification → `.bak` rotation → atomic `Replace/Move`).
- **Consequences:** Verified corruption recovery (`MetaProfileStoreTests` `PASS`) and zero P2W stat inflation in matches.

### `ADR-008` — Pure Modular Co-op Zombies Codebase (`118` Active Scripts)
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Legacy survival/open-world scripts create dead code, circular dependencies, and compile bloat.
- **Decision:** Maintain a clean separation between `LastSignal.CoopZombies.*` (`27` scripts) and the pruned, modular `LastSignal.Runtime` (`91` scripts across `10` domain-aligned folders: `AI`, `Audio`, `Character`, `Combat`, `Input`, `Interaction`, `Noise`, `Player`, `Rendering`, `VFX`).
- **Consequences:** Fast incremental compiles, clean adapter bridges (`S005–S018`), and zero dead legacy dependencies.

### `ADR-009` — Hard Out-of-Scope Firewall (`OUT_OF_SCOPE` for v1.0)
- **Status:** `CONFIRMED` · **Effective:** Permanent for v1.0
- **Decision:** The following features are **explicitly banned** from v1.0 production:
  - Open-world exploration, survival hunger/thirst/temperature meters, free-form base building, or drivable vehicles.
  - PvP competitive modes, Friendly Fire enabled by default, or cross-platform console ports.
  - Dedicated cloud servers, Host Migration mid-match (`REQ-NET-003`), or Solo mid-match save/resume (`D-004`).
  - Microtransactions, paid loot boxes, or pay-to-win damage boosters.
- **Consequences:** Protects the 3–6 month timeline and prevents feature creep from derailing `G3` and `G6`.

### `ADR-010` — Single Balance Authority (`BL-CZ-*` & `BalanceCatalog.cs`) with Checksum Handshake
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Decision:** All numerical game parameters live in `BalanceCatalog.CreateDefaultV2()`. Clients joining a Steam/NGO lobby transmit `BalanceCatalog.ComputeChecksum()` (SHA-256); mismatches are immediately rejected (`REQ-DAT-002`).
- **Consequences:** Eliminates silent client/host desyncs caused by mismatched tuning files or tampered builds.

### `ADR-011` — Pure C# Domain (`noEngineReferences: true`) & Idempotent `CoopEconomyEscrow`
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Decision:** `LastSignal.CoopZombies.Domain.asmdef` enforces `"noEngineReferences": true` and `"references": []`. Every economy mutation requires a unique `CommandId(int PlayerSlot, long Sequence)` validated by `CoopEconomyEscrow` to reject duplicate RPCs (`TransactionStatus.DuplicateCommand`).
- **Consequences:** Enables sub-second `.NET 9` automated verification without launching Unity and eliminates double-spend race conditions under packet loss.

### `ADR-012` — Asset-Free-First (`S001–S042` → `G3`) & Windows Retail QA Authority
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Decision:** Paid Synty POLYGON assets remain locked behind Gate `G3` (`S042`). Furthermore, macOS Editor FPS is explicitly disqualified as a release performance metric; final frame-time certification (`p95 <= 16.67 ms` @ 1080p High, 4P + 40 zombies + 4 flashlights) is conducted exclusively on **Windows 10/11 DX11/DX12 Standalone Player** builds (`REQ-PERF-001`).

---

## 4. Locked Decision Register (`D-001` – `D-008`)

| Decision ID | Topic | Locked Resolution | Lock Status | Target Enforcement Sprint / Gate |
|---|---|---|---|---|
| **`D-001`** | **Art Direction** | **Low-Poly POLYGON (`URP 17.5.0`)** with Cold Tactical Night palette (`#252B2F`, `#3F464B`, `#D99B26`, `#38BDF8`, `#C044E5`, `#2EC770`). Zero-code swap via `CoopPolygonThemeCatalog`. Purchase deferred until `G3` PASS. | `LOCKED (2026-12-02)` | Lock `S002 (G0)` · Purchase/Import `S043 (P04)` |
| **`D-002`** | **Netcode Stack** | **Unity Netcode for GameObjects (`NGO 2.x`)** + Steam Networking Sockets P2P Relay behind `ICoopNetworkTransport` (`LS_HAS_NGO` conditional compile). | `LOCKED (2026-12-02)` | Lock `S002 (G0)` · Integration `S019–S030 (G2)` |
| **`D-003`** | **Late-Join Policy** | Clients may join an active lobby via invite or room code through **Wave 1–3** (`CurrentWave <= 3`). Joins at Wave 4+ enter Spectator until next wave or are restricted to Lobby. | `CONFIRMED` | `S029 (G2)` |
| **`D-004`** | **Solo Mid-Match Save** | Deferred out of v1.0 (`DEFERRED`). Target session length is `25–45 min` to Wave 15 Exfil; local `Esc` Pause covers interruptions. | `DEFERRED` | Re-evaluate post-`G5` (`S064`) |
| **`D-005`** | **Friendly Fire** | **Disabled by default** to prevent griefing in co-op kiting corridors; optional Hardcore Lobby Mutator flag available for private lobbies. | `CONFIRMED` | `S026–S028 (G2)` |
| **`D-006`** | **Starting Loadout** | Every player spawns with `M9 Tact-9mm` (`wpn_m9_9mm`, `15/120`), `CrowbarLowPoly` melee, `500 SP`, `0 Salvage`, `100 HP`, `0 AP`. | `IMPLEMENTED` | Verified `S002 (G0)` |
| **`D-007`** | **Commercial Launch & Pricing** | Steam Early Access / 1.0 launch target in the `\$14.99–\$19.99` indie co-op tier, preceded by a free Public Steam Demo (`G5`). | `CONFIRMED` | `S064 (G5)` · `S065–S072 (G6)` |
| **`D-008`** | **Squad Communication** | Mandatory 6-way **Tactical Ping Wheel** (`Middle Click`) with localized audio/HUD callouts for mic-free coordination; Steam Voice optional. | `CONFIRMED` | `S035 (G3)` |

---

## 5. Change Control & Escalation Protocol

```mermaid
flowchart TD
    Req["Proposed Scope / Balance / Architecture Change"] --> CheckADR{"Violates ADR-001..012<br/>or D-001..D-008?"}
    CheckADR -->|No| Minor["Standard Sprint Task<br/>Update BalanceCatalog + Docs + Tests"]
    CheckADR -->|Yes| DCR["Draft Decision Change Request<br/>(08_Decision_Change_Template.md)"]
    DCR --> Impact["Assess Schedule, Netcode, Asset-Free-First<br/>& Gate (G0..G6) Impact"]
    Impact --> Owner{"Project Owner Approval?"}
    Owner -->|Rejected| Archive["Log Rejection & Keep Current Lock"]
    Owner -->|Approved| Update["Update ADR/D-Record + Traceability Matrix<br/>+ Re-run Static Audit & Checksum"]
```

### 5.1 Non-Negotiable Audit Gates
Before any sprint in `S001–S072` closes, the following automated boundary checks must return zero violations:
1. `python3 Tools/cz-s001-verify.py static-audit` → `PASS_STATIC_AUDIT` (`noEngineReferences: true`, `0` illegal cross-assembly references, `0` scripts inside `Assets/ThirdParty/`).
2. `python3 Tools/cz-s002-verify.py static-audit` → `PASS_S002_STATIC_AUDIT` (`activeInputHandler: 1`, `0` `UnityEngine.Input.` calls, `URP 17.5.0` clean).
3. `dotnet test` / `CzDomainVerify` → `100% PASS` on all Pure C# Domain tests (`25+` growing to `80+` tests across `P00–P03`).

---

## 6. Deep-Dive Architectural Boundary Specifications

### 6.1 Pure C# Domain Contract (`LastSignal.CoopZombies.Domain`)
The following `.asmdef` manifest is enforced verbatim across `S001–S072` and audited on every commit by `Tools/cz-s001-verify.py`:

```json
{
  "name": "LastSignal.CoopZombies.Domain",
  "rootNamespace": "LastSignal.CoopZombies.Domain",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": true
}
```

#### Allowed vs. Prohibited Dependencies in Domain Layer
| Dependency Category | Allowed? | Concrete Examples | Enforcement Mechanism |
|---|---|---|---|
| .NET BCL Primitives & Collections | **YES** | `System`, `System.Collections.Generic`, `System.Text`, `System.Security.Cryptography` | Compiler + `.NET 9` `CzDomainVerify` |
| Deterministic Math | **YES** | `System.Math`, `System.MathF`, custom `CoopVector3` / `CoopQuantization` structs | Compiler + `noEngineReferences: true` |
| Unity Engine Types | **FORBIDDEN** | `UnityEngine.Vector3`, `MonoBehaviour`, `ScriptableObject`, `Time.deltaTime` | Unity `.asmdef` build error + `cz-s001` |
| Unity Netcode Types | **FORBIDDEN** | `NetworkBehaviour`, `NetworkVariable<T>`, `FastBufferWriter` | Unity `.asmdef` build error + `cz-s001` |
| Runtime Game Assembly | **FORBIDDEN** | `LastSignal.Runtime.*`, `WeaponController`, `ZombieController` | Zero `.asmdef` references |
| Non-Deterministic Wall Clock | **FORBIDDEN** | `DateTime.Now`, `System.Random()` without explicit seed inside simulation | Code review + Unit test determinism checks |

### 6.2 Scope Boundary Decision Matrix (`IN_SCOPE` vs `DEFERRED` vs `OUT_OF_SCOPE`)

| Feature / Capability | v1.0 Classification | Governing ADR/D | Rationale & Alternative in v1.0 |
|---|---|---|---|
| 1–4P Listen-Server Co-op via Steam P2P Relay | `IN_SCOPE` | `ADR-001`, `D-002` | Zero server hosting cost; native Steam friend invite + room code. |
| 1P Solo Mode with `Esc` Full Pause & Self-Revive | `IN_SCOPE` | `ADR-001`, `REQ-VIS-001` | Uses `LocalLoopbackTransportAdapter` with zero network sockets. |
| 3 Hand-Crafted Single-Resident Arenas (`120–160 m`) | `IN_SCOPE` | `ADR-003` | *Ash Creek*, *Pine Ridge Mill*, *Blackwater Clinic* (`100%` baked NavMesh & Occlusion). |
| 2-Slot Firearm Loadout + `CrowbarLowPoly` Melee | `IN_SCOPE` | `ADR-005`, `D-006` | Keeps combat tempo brisk; eliminates grid-inventory pause friction. |
| 5-Stage Interruptible Reload + `0.45 m` Swarm Grace | `IN_SCOPE` | `ADR-006`, `REQ-CMB-001` | Signature tactile combat identity differentiating from arcade clones. |
| `OpenFracture` Limb Severing & Deliberate Crawlers | `IN_SCOPE` | `ADR-006`, `REQ-CMB-002` | Tactical wave pacing tool; `Reduced Gore` preserves Crawler mechanic. |
| Guided 3-Step Relay Quest + Wave `15+` Exfil / Endless | `IN_SCOPE` | `ADR-006`, `REQ-VIS-002` | Gives squads a concrete `25–45 min` victory condition plus infinite replayability. |
| Secret Hardcore Easter Egg + `6`-Perk Expansion | `IN_SCOPE` (`S058`) | `LS-DOC-16` | Rewards veteran CoD Zombies puzzle solvers without blocking casual players. |
| Solo Mid-Match Save & Resume | `DEFERRED` | `D-004` | Sessions average `25–45 min`; re-evaluate post-`G5` based on Demo feedback. |
| Dedicated Linux/Windows Headless Servers | `OUT_OF_SCOPE` | `ADR-009` | Violates solo/indie ops budget; Listen-Server Steam P2P is sufficient for 1–4P PvE. |
| Mid-Match Host Migration | `OUT_OF_SCOPE` | `ADR-009`, `REQ-NET-003` | High complexity/desync risk; mitigated via `MetaProfileStore.FlushHostDropProgress`. |
| Open-World Survival (Hunger/Thirst/Vehicles/Building) | `OUT_OF_SCOPE` | `ADR-009` | Permanently outside product vision; rejected on sight. |
| Competitive PvP / Default Friendly Fire | `OUT_OF_SCOPE` | `ADR-009`, `D-005` | Pure PvE co-op focus; optional private-lobby Hardcore mutator only. |
| Paid Microtransactions / P2W Boosters | `OUT_OF_SCOPE` | `ADR-007`, `D-007` | Premium `\$14.99–\$19.99` Steam release; all Armory unlocks earned via gameplay. |

---

## 7. Governance Audit Trail & Compliance Verification Commands

### 7.1 Automated Static Audits (Bucket A)
Every sprint closure executes the following CLI suite from the Unity repository root:

```bash
# 1. Domain boundary, ThirdParty immutability, orphan .meta & legacy token audit
python3 Tools/cz-s001-verify.py static-audit

# 2. New Input System (activeInputHandler: 1), zero UnityEngine.Input., URP 17.5.0 lock
python3 Tools/cz-s002-verify.py static-audit

# 3. Offline .NET 9 Pure C# Domain Test Suite (25/25 baseline -> 80+ by G3)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --verbosity normal
```

### 7.2 Failure Modes & Remediation Protocol
| Audit Failure Signature | Root Cause | Mandatory Remediation |
|---|---|---|
| `ERR_DOMAIN_UNITY_REF` | `using UnityEngine;` added inside `CoopZombies/Domain/` | Extract Unity dependency behind an interface in `Domain` and implement adapter in `Runtime`. |
| `ERR_LEGACY_INPUT_CALL` | `Input.GetKey*` or `Input.GetAxis*` detected | Replace with `PlayerInputReader` / `UnityEngine.InputSystem.InputAction`. |
| `ERR_THIRDPARTY_SCRIPT` | Custom `.cs` file placed inside `Assets/ThirdParty/` | Relocate script to `Assets/LastSignal/Scripts/` and preserve vendor `.meta`. |
| `ERR_PRE_G3_POLYGON_REF` | Direct paid POLYGON prefab path referenced before `S043` | Route reference exclusively through `CoopPolygonThemeCatalog.asset`. |
| `ERR_CHECKSUM_MISMATCH` | `BalanceCatalog.cs` edited without updating `BL-CZ-*` docs/tests | Synchronize `14_Balance_Catalog_BL_CZ.md` and update expected SHA-256 test fixture. |

### 7.3 Decision Sign-Off Ledger
| Record ID | Date | Approver | Scope Covered | Evidence Artifact |
|---|---|---|---|---|
| `S001-SIGN` | `2026-12-02` | Project Owner | `ADR-001..012`, Pure C# Domain `9` scripts, `25/25 PASS` | `06_Implementation_Records/S001_Foundation/03_S001_Completion_Report.md` |
| `D001-LOCK` | `2026-12-02` | Project Owner | Low-Poly POLYGON (`URP 17.5.0`), Purchase at `S043` (`G3+`) | `06_Implementation_Records/S002_Lock_and_Arena/01_D001_Art_Direction_Lock.md` |
| `D002-LOCK` | `2026-12-02` | Project Owner | Unity NGO `2.x` + Steam P2P (`LS_HAS_NGO`) | `06_Implementation_Records/S002_Lock_and_Arena/02_D002_Netcode_Stack_Lock.md` |
| `G0-PENDING` | Pending | Project Owner | Unity Editor `CZ_Arena_AshCreek` + `25/25` EditMode TestRunner | `06_Implementation_Records/S002_Lock_and_Arena/04_S002_Owner_Handoff.md` |
---


---

# Chapter 2 — Product Vision & Core Gameplay Loops

> *Source Specification:* `01_Governance_and_Vision/02_Vision_and_Game_Loops.md`

# Product Vision, Competitive Positioning & Core Gameplay Loops

> **Elevator Pitch:** **Project: Last Signal** fuses the iconic round-based arena pacing of *Call of Duty: Black Ops Zombies* (zone doors, Wall Buys, `950 SP` Mystery Supply Box, Facility Power Grid, 6 Field Perks, Tier I–III Overclock) with **5-stage interruptible mechanical reloads**, **physical `OpenFracture` limb dismemberment and deliberate Crawler tactics**, **window barricade fortification**, and a **3-Step Guided Relay Quest culminating in Wave 15+ Exfil Siege or Endless Mode** — crafted in a stark **Cold Tactical Night Low-Poly POLYGON** aesthetic for **1–4 Player Co-op** and full **1P Solo**.

---

## 1. Strategic Market Positioning & Target Audience

### 1.1 Target Player Personas
1. **The Classic Round-Based Co-op Veteran (Primary — 50%):** Players with hundreds of hours in *Black Ops 1–3 Zombies*, *Sker Ritual*, and *Killing Floor 2*. They crave tight kiting ("training") physics, crisp head-pop audio feedback, clear economic trade-offs (door vs. perk vs. box), and high-skill clutch revives without AAA bloat or 150 GB installs.
2. **The Tactical Indie Squad (Secondary — 35%):** 2–4 friend groups on Steam looking for a `\$14.99–\$19.99` drop-in co-op session (`25–45 minutes`) that runs smoothly at `60+ FPS` on mid-range hardware (`RTX 3060` / laptops), requires zero external server setup, and offers a clear win condition (**Wave 15+ Exfil**) alongside high-wave bragging rights.
3. **The Solo High-Round Optimizer (Tertiary — 15%):** Solo players who demand `Esc` Pause support (`REQ-VIS-001`), fair Self-Revive mechanics, and 100% solo-completable Relay Quests and Secret Easter Eggs (`REQ-VIS-002`).

### 1.2 Competitive Differentiation Matrix

| Dimension | *CoD: Black Ops Zombies* | *Sker Ritual* | *Killing Floor 2* | **Project: Last Signal (v4.0)** |
|---|---|---|---|---|
| **Core Loop** | Round-based arenas, doors, perks, PaP, cryptic EE | 4P indie round-based + guided quest + hidden EE | Wave arena + trader pod between waves | **Classic round-based arena + Guided Relay Quest + Wave 15+ Exfil/Endless + Secret EE** |
| **Gunfeel & Reload** | Arcade fast reload | Arcade reload | High-detail tactical reload & gore | **5-Stage interruptible mechanical reload + `0.45 m` swarm grace + 4-tier hitmarkers** |
| **Dismemberment & Tactics** | Grenade crawlers | Basic gore | Visual gore, minimal crawler pacing | **Intentional `OpenFracture` leg severing (`45%` limb HP) → `0.85 m/s` Crawler pacing control** |
| **Atmosphere & Clarity** | Varied sci-fi/horror | Victorian fog horror | Dark industrial realism | **Cold Tactical Night Low-Poly POLYGON (`#252B2F` + `#D99B26` amber → `#38BDF8` Power cyan)** |
| **Install & Performance** | `100+ GB` AAA install | Mid-weight Unreal | `80+ GB` Unreal 3 | **Lightweight Unity 6 URP `17.5.0` (`<= 150` DC, `p95 <= 16.67 ms` @ 1080p High)** |

---

## 2. Five Immutable Product Pillars

1. **Weighty Tactical Gunfeel & Intentional Dismemberment (`S005–S014`):**
   Every bullet carries distinct physical and economic feedback. Headshots trigger crisp amber hitmarkers, `OpenFracture` head-pops, and `+100 SP`. Shooting legs past `45%` total HP threshold severs the limb without killing the zombie, converting it into a **`0.85 m/s` Crawler** so squads can deliberately slow the end of a wave to repair barricades, buy perks, or align a Relay node.
2. **Darkness-to-Power Contrast & Fortification (`S017`, `S033`):**
   Every match begins in oppressive Cold Tactical Night darkness illuminated only by emergency amber lights (`#D99B26`), muzzle flashes, and 4 player flashlight cones. Boarding exterior windows (`0–6` planks) buys precious breathing room. Activating the **Main Power Generator (`1500 SP`)** transforms the arena — snapping on cold cyan floodlights (`#38BDF8`), energizing all 6 Field Perk machines, enabling the magenta Overclock Bench (`#C044E5`), and arming map traps.
3. **Breathing Wave Rhythm & Escalating Threats (`WaveDirectorDomain`):**
   Waves never blur into monotonous noise. Intermissions allow tactical spending; Wave 3 introduces vaulting *Runners*; Wave 5 triggers a **Blackout Storm Wave** (flickering lights, fog, flanking *Stalkers*, ending with a guaranteed **Max Ammo** + `+100 Salvage`); Wave 7 introduces bullet-resistant *ArmoredRiot* units; Waves 10/15/20 unleash the **Signal Husk Boss** with `3.0x` back-nodule weakpoints.
4. **Co-op Interdependence & `45s` Revive Drama (`S026–S028`):**
   Squads pool map expansion (`Zone Doors`, `Power`), share **5 Power-Up Drops**, communicate mic-free via the **6-Way Tactical Ping Wheel**, and face high-stakes rescue sprints during the **`45s` Downed bleedout timer** — rescuing within the first **`15s` preserves 100% of Perks**, while every `10s` afterward strips one Perk (`REQ-SUR-001`).
5. **Dual-Path Climax: Exfil Victory or Endless Glory (`S031–S032`):**
   Players are never forced to end a run solely by dying. Completing the 3-step Guided Relay Quest unlocks the **Exfil Radio** at **Wave `15+`**, letting the squad choose between a high-intensity **`90s` Exfil Siege** for a clean Victory bonus or pushing into **Endless Mode** for leaderboard records and the Secret Hardcore Easter Egg (`S058`).

---

## 3. Nested Gameplay Loops & Emotional Pacing Curve

### 3.1 Micro Loop (`2–15 Seconds` — Moment-to-Moment Combat)
```mermaid
flowchart LR
    Kite["Kite & Gather Horde<br/>(4.6 m/s walk / 7.2 m/s sprint)"] --> Target["Prioritize Threat<br/>(Howler Scream / Runner / Leg for Crawler)"]
    Target --> Fire["Fire / Aim Weakpoint<br/>(4-Tier Hitmarker + +10 SP/hit)"]
    Fire --> Reload["Manage 5-Stage Reload<br/>(Interruptible via Sprint/Melee)"]
    Reload --> Shove["Quick-Melee Crowbar (V)<br/>if Surrounded (+130 SP kill)"]
    Shove --> Kite
```

### 3.2 Meso Loop (`2–5 Minutes` — Wave Economy & Spatial Expansion)
1. **Wave Combat:** Accumulate **Signal Points (`SP`)** from hits (`+10`), kills (`+60–500`), headshots (`+100`), and melee (`+130`), plus **Salvage** drops (`+10–75`).
2. **Wave Tail Control:** Leave 1–2 **Crawlers** alive at wave end to safely repair exterior window barricades (`+15 SP/plank`, `150 SP/wave` cap) and coordinate next purchases.
3. **Strategic Spending Decision:**
   - *Early (`W1–W4`):* Open first Zone Door (`750 SP`), acquire reliable Wall Buy (`357 Revolver 750 SP` or `Compact-45 1250 SP`), save for Facility Power (`1500 SP`).
   - *Mid (`W5–W10`):* Power On → secure core Field Perks (`VanguardRig 2500 SP`, `QuickHands 2000 SP`) → roll Mystery Supply Box (`950 SP`) or upgrade primary at Overclock Tier I (`2500 SP + 50 Salvage`).
   - *Late (`W11–W20+`):* Push Overclock Tier II (`5000 SP + 120 Salvage`) & Tier III (`10000 SP + 250 Salvage`), socket Signal Ammo Mods (`1500 SP + 60 Salvage`), replenish Armor Plates (`50 Salvage`), align Relay Nodes.

### 3.3 Macro Loop (`25–45 Minutes` — Full Match & Meta-Progression)
1. **Lobby & Armory Prep:** Choose Solo or 2–4P Steam P2P Lobby, select arena, equip unlocked cosmetic optics/camos (`MetaProfileStore`, zero P2W stats).
2. **Guided Relay Progression:** Power On → Defend 3 Relay Nodes (`20s` each, `+500 SP` squad bonus) → Unlock Exfil Radio at Wave `15+`.
3. **Climax Resolution:** Extract via `90s` Exfil Siege (`VictoryExfil`) or continue into `EndlessMode` (or unlock `ExpandedMaxPerkSlots = 6` via the Secret Easter Egg).
4. **Atomic Meta Settlement:** Flush Account XP, Weapon Mastery kills/headshots, Map Best Wave, Fastest Exfil, and Badges atomically to `MetaProfileStore` (including on Host Drop via `REQ-SAV-001`).

### 3.4 Wave 1 → Wave 30 Emotional & Economic Tension Curve

| Wave Band | Zombie HP $H(w)$ | Dominant Threats | Economic Focus | Target Emotional State |
|---|---:|---|---|---|
| **Waves `1–3`** | `100 – 190` | `Shambler`, `Runner` (W3) | Barricades, `750 SP` Door, `750–1250 SP` Wall Buy | Controlled tension, flashlight atmosphere, SP farming |
| **Waves `4–6`** | `235 – 325` | `Howler` (W5), **Blackout `Stalker` (W5)** | Facility Power (`1500 SP`), first Perks, Supply Box (`950 SP`) | First major spike; darkness/fog dread → relief on Power On + Max Ammo |
| **Waves `7–10`** | `370 – 511` | `ArmoredRiot` (W7), **`SignalHusk` Boss (W10)** | Overclock Tier I (`2500+50`), Ammo Mod (`1500+60`), Armor | Tactical target switching, teamwork under boss pressure |
| **Waves `11–15`** | `567 – 860` | Full 6-archetype mix + **Exfil Unlock (W15)** | Overclock Tier II (`5000+120`), 4 Perks, 3 Relay Nodes | Mastery peak; high-stakes choice between `90s` Exfil or Endless |
| **Waves `16–30+`** | `955 – 4120+` | Double `SignalHusk` (W20), high-speed hordes | Overclock Tier III (`10000+250`), Traps (`1000 SP`), Crawlers | Pure survival adrenaline, clutch revives, skill-ceiling showcase |

---

## 4. Complete Match State Machine (`WaveDirectorDomain.MatchPhase`)

```mermaid
stateDiagram-v2
    [*] --> Lobby: "Steam P2P / LocalLoopback"
    Lobby --> Intermission: "StartMatch() [BalanceCatalog Checksum OK]"
    Intermission --> Spawning: "BeginNextWave() [Wave % 5 != 0]"
    Intermission --> BlackoutWave: "BeginNextWave() [Wave % 5 == 0]"
    Spawning --> Active: "SpawnQueue Emptied (All Wave Zombies Spawned)"
    Active --> Intermission: "RemainingTotal == 0"
    BlackoutWave --> Intermission: "RemainingTotal == 0 [Grant Max Ammo + 100 Salvage]"
    Intermission --> ExfilSiege: "Wave >= 15 & Relay Complete & Squad Votes Exfil"
    Active --> ExfilSiege: "Exfil Triggered"
    ExfilSiege --> VictoryExfil: "90s Survived & Exfil Zone Cleared"
    Intermission --> EndlessMode: "Wave >= 15 & Squad Continues"
    EndlessMode --> Spawning: "Next Endless Wave"
    Active --> SquadWipe: "All Living Players Downed/Dead"
    BlackoutWave --> SquadWipe: "All Living Players Downed/Dead"
    ExfilSiege --> SquadWipe: "All Living Players Downed/Dead"
    EndlessMode --> SquadWipe: "All Living Players Downed/Dead"
    VictoryExfil --> [*]: "Atomic MetaProfileStore Commit"
    SquadWipe --> [*]: "Atomic MetaProfileStore Commit"
```

---

## 5. Solo & Co-op Parity Requirements (`REQ-VIS-001` – `REQ-VIS-004`)

| Req ID | Rule Statement | Architectural Enforcement | Verification Method |
|---|---|---|---|
| **`REQ-VIS-001`** | **True Solo Pause:** In 1P Solo (`LocalLoopbackTransportAdapter`), pressing `Esc` sets `Time.timeScale = 0`, suspends AI/timers, and pauses audio. In 2–4P Co-op, `Esc` opens the menu overlay without pausing simulation. | `CoopZombieMatchController.TogglePause()` inspects `IsSinglePlayerSession` | PlayMode (1P) + MPPM (2P) |
| **`REQ-VIS-002`** | **100% Solo Completable:** No zone door, generator, Relay node defense, or Easter Egg puzzle may require simultaneous multi-player standing plates or synchronized dual-switches. Solo starts with `1` Self-Revive (`+2` craftable at `150 Salvage`, max `3`). | Relay Quest Controller + `PlayerMatchLedger.SelfReviveCharges` | EditMode + Full 1P Wave 15 Exfil Run |
| **`REQ-VIS-003`** | **RNG Softlock Immunity:** Even if a player never rolls a Wonder Weapon from the `950 SP` Supply Box, deterministic Wall Buys (`AR-556`, `M870`, `MK14`) scaled via Overclock Tier I–III and Ammo Mods mathematically beat Wave 15 Exfil and Wave 25+ Endless. | `BalanceCatalog` DPS vs. $H(w)$ curves (`BL-CZ-WPN`) | Automated DPS Curve Audit (`S041`) |
| **`REQ-VIS-004`** | **Wave-Start Respawn:** Any player who bleeds out mid-wave enters Spectator mode and automatically respawns at the next `Intermission` with `M9 Tact-9mm` (`15/120`), `100 HP`, and `0` retained Perks. | `CoopZombieMatchController.RespawnSpectatorsOnIntermission()` | MPPM 4P Bleedout Test (`S028`) |

---

## 6. Deep Design Analysis: Match Flow, Edge Cases & Player Psychology

### 6.1 First-Three-Minutes Onboarding Experience (Zero-Tutorial Design)
Playtest KPI `KPI-ONB-01` requires 90%+ of first-time players in the `G5` External Playtest (`S062`) to understand movement, barricade repair, Wall Buys, and Zone Doors within **180 seconds** without reading a text manual:
1. **0:00–0:20 (Spawn Orientation):** Players spawn inside *Zone 0 (Start Outpost)* facing an illuminated emergency amber wall chalk outline (`357 Signal Revolver — 750 SP`), an open exterior window with `2/6` planks missing, and a locked Zone Door displaying a clear diegetic `[E] Open North Warehouse — 750 SP` beacon.
2. **0:20–1:00 (First Contact & Feedback Loop):** Wave 1 spawns `10` (1P) to `24` (4P) slow `Shamblers` (`1.8 m/s`, `100 HP`) outside the 4 exterior windows. Players hear wood splintering, repair a plank (`+15 SP` floating toast), fire `M9 Tact-9mm` (`+10 SP` hitmarker, `+100 SP` amber headshot pop), and experience the first 5-stage reload.
3. **1:00–3:00 (First Economic Decision):** By Wave 2 end, each player holds `~1,100–1,600 SP`. They immediately face the signature CoD Zombies trade-off: buy the `750 SP` Wall Weapon for safer headshots or pool `750 SP` to breach the Zone Door toward the Facility Power Generator.

### 6.2 Wave Intermission & Pacing State Rules
| Match Phase | Duration / Trigger | Allowed Player Actions | AI / Spawn Behavior | Lighting & Audio State |
|---|---|---|---|---|
| `Lobby` | Until all players Ready | Map select, Armory cosmetics, Invite/Code | None | Lobby ambient loop |
| `Intermission` | `12.0 s` countdown (`5.0 s` Wave 1) | Spend SP/Salvage, repair barricades, swap weapons, vote Exfil (`W15+`) | Zero spawns; spectators respawn (`REQ-VIS-004`) | Subtle wave-clear chime; floodlights steady |
| `Spawning` | Until `SpawnQueue.Count == 0` | Full combat + interactions | Spawns up to `C_active(p)` cap (`24..36`, max `40`) | Normal tactical night or Power-On cyan |
| `Active` | Until `AliveZombies == 0` | Full combat + Crawler pacing | Last 3 zombies trigger *Last-Three Sprint* (unless Crawler) | Combat intensity mix |
| `BlackoutWave` | Every 5th wave (`W5, W10, W15...`) | Full combat; flashlight critical | `Stalkers` + `Howlers` (+ `SignalHusk` on W10/15/20) | Floodlights dim/flicker; dense fog; storm audio |
| `ExfilSiege` | `90.0 s` timer + zone clear | Hold Exfil pad; traps & overclock active | Accelerated mixed wave + `SignalHusk` pressure | Green/Amber Exfil beacon (`#2EC770`); urgent siren |
| `EndlessMode` | Wave `16+` onward | Full combat + Secret EE (`S058`) | Exponential HP scaling (`1.11x` → `1.05x`, cap `5500`) | Cycles normal/Blackout every 5 waves |
| `VictoryExfil` | Match end screen | Review scoreboard, XP, Mastery, Return to Lobby | All AI despawned cleanly | Victory sting; atomic `MetaProfileStore` flush |
| `SquadWipe` | All players Downed/Dead | Review scoreboard, XP, Retry / Lobby | AI idle/despawn | Defeat sting; atomic `MetaProfileStore` flush |

### 6.3 Edge-Case Parity Matrix (Solo vs. 2–4P Co-op)

| Edge Case Scenario | 1P Solo Behavior | 2–4P Co-op Behavior | Governing Requirement |
|---|---|---|---|
| Player presses `Esc` mid-wave | Simulation freezes (`Time.timeScale = 0`), audio pauses, timers halt | Pause overlay opens; simulation, zombies, and timers continue live | `REQ-VIS-001` |
| Player hits `0 HP` | Auto-consumes `Self-Revive` charge (`4.0s` bar) if `> 0`; else immediate `SquadWipe` | Enters `45s` Downed state with `M9 Tact-9mm`; teammates revive (`4.0s` / `2.0s`) | `REQ-SUR-001`, `REQ-VIS-002` |
| Player holds last Crawler for > 5 min | Crawler remains alive unless `> 45 m` away (`RequeueStrandedZombie` keeps HP) | Same; prevents accidental softlock if Crawler falls out of bounds | `REQ-AI-003` |
| Relay Node `20s` defense active | Solo player defends 1 node at a time; progress pauses (does not reset) if stepped out briefly | Any squad member inside radius advances progress; multiple players speed up by `+15%` each | `REQ-VIS-002` |
| Exfil Radio vote at Wave `15+` | Single interact starts `90s` Exfil Siege immediately | Majority vote (`2/2`, `2/3`, `3/4`) within `15s` starts Exfil; ties default to Endless | `LS-DOC-16` |
| Client disconnects on Wave `8` | N/A | `WaveDirectorDomain.OnPlayerDisconnected` scales remaining queue; downed disconnect cancels wipe check | `REQ-NET-002` |
| Host crashes / closes app on Wave `14` | Local `MetaProfileStore` already commits on wave-clear checkpoints | Clients receive clean Host-Disconnect modal + `FlushHostDropProgress` saves all earned XP/Mastery | `REQ-NET-003`, `REQ-SAV-001` |

### 6.4 Session KPIs & Playtest Validation Targets
| Metric | Target Band (`G3` Internal) | Target Band (`G5` External 15–30P) | Measurement Source |
|---|---|---|---|
| Time to First Door Open | `2.0 – 4.0 min` | `2.5 – 4.5 min` | Telemetry Event `ZONE_DOOR_OPENED` |
| Time to Facility Power On | `6.0 – 10.0 min` | `7.0 – 12.0 min` | Telemetry Event `POWER_ONLINE` |
| Wave 15 Exfil Reach Rate (4P) | `>= 60%` of coordinated squads | `35% – 55%` of mixed-skill squads | Match Outcome Telemetry |
| Average Run Duration (to W15 Exfil) | `25 – 38 min` | `28 – 45 min` | Session Timer |
| Deliberate Crawler Usage Rate | `>= 1` per match by experienced players | `>= 30%` of squads discover/use by run 3 | `LIMB_SEVERED_CRAWLER` Event |
| P0/P1 Crash or Softlock Rate | `0` across 10 consecutive matches | `0` across 2-hour Windows 4P Soak | QA Gate `G3` & `G5` Logs |
---


---

# Chapter 3 — Player Input, Kiting Movement & CSP

> *Source Specification:* `02_Game_Design/01_Input_and_Kiting_Movement.md`

# Player Input, Kiting ("Train") Locomotion Physics & New Input System Architecture

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Defines the authoritative first-person movement physics, kiting ("training") turn radii, Unity New Input System action maps (`activeInputHandler: 1`), ADS/camera recoil curves, and 30 Hz Client-Side Prediction (CSP) with smooth server reconciliation.

---

## 1. Kiting ("Train") Locomotion Physics & Feel Targets

In classic *Black Ops Zombies* arenas, survival depends on crisp, predictable kiting ("training") around `10–14 m` courtyards and `4.5 m` corridors while weaving past `40` active zombies. Movement MUST feel snappy, grounded, and free of sluggish inertia.

### 1.1 Kinematic State Machine
```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Walk: "MoveInput > 0.1"
    Walk --> TacticalSprint: "Sprint Held & ForwardDot > 0.7 & Stamina > 0 & !ADS"
    TacticalSprint --> Walk: "Sprint Released | Stamina == 0 | Fire/ADS"
    Walk --> Crouch: "Crouch Toggle/Hold (C)"
    TacticalSprint --> Crouch: "Crouch Pressed (Tactical Slide-Stop)"
    Walk --> Airborne: "Jump (Space) & Grounded"
    TacticalSprint --> Airborne: "Jump (Space) & Grounded"
    Airborne --> Walk: "Grounded & LandRecovery (0.08s)"
    Walk --> DownedCrawl: "HP == 0 (Co-op)"
    DownedCrawl --> Walk: "Revived (1.5s Invuln)"
```

### 1.2 Velocity, Acceleration & Stamina Profiles
| Locomotion State | Base Speed (`m/s`) | With `Overdrive` Perk (`+12%`) | Ground Accel (`m/s²`) | Ground Decel (`m/s²`) | Stamina Drain/Regen |
|---|---:|---:|---:|---:|---|
| **Forward Walk** | `4.60` | `5.15` | `38.0` | `44.0` | `+22 / s` (`+30.8 / s` Overdrive) |
| **Strafe / Backpedal (`0.85x`)** | `3.91` | `4.38` | `34.0` | `40.0` | `+22 / s` (`+30.8 / s` Overdrive) |
| **Tactical Sprint** | `7.20` | `8.06` | `32.0` | `42.0` | `-18 / s` (Max Stamina `100`, `5.55 s` burst) |
| **ADS Walk (`0.65x`)** | `2.99` | `3.35` | `28.0` | `36.0` | `+16 / s` |
| **Crouch Walk (`0.55x`)** | `2.53` | `2.83` | `26.0` | `34.0` | `+25 / s` |
| **Downed Crawl** | `1.10` | `1.10` | `14.0` | `20.0` | Disabled |
| **Jump Apex / Gravity** | Height `1.15 m` | Height `1.15 m` | Gravity `-22.0 m/s²` | Air Control `0.25x` | `-10` Stamina per jump |

### 1.3 Low-Obstacle Mantle / Vaulting Rules
- **Step Offset:** `0.42 m` on `CharacterController` so stairs, curbs, and debris never snag during backward kiting.
- **Slope Limit:** `46°` maximum walkable slope; steeper surfaces apply smooth slide deflection rather than upward clipping.
- **Anti-Snag Capsule:** Radius `0.38 m`, standing height `1.80 m` (camera eye `1.64 m`), crouched height `1.15 m` (camera eye `1.02 m`).

---

## 2. Unity New Input System Action Map (`activeInputHandler: 1`)

Per `ADR-002`, legacy `UnityEngine.Input` is strictly forbidden. All inputs flow from `Assets/LastSignal/Settings/Input/LastSignalInputActions.inputactions` into `PlayerInputReader.cs` (bridged to `CoopPlayerController` in `S005`).

| Action Map | Action Name | Default KBM Binding | Default Gamepad Binding | Trigger Mode | Sprint |
|---|---|---|---|---|---|
| `Gameplay` | `Move` | `W/A/S/D` | Left Stick | Value (`Vector2`) | `S002` |
| `Gameplay` | `Look` | Mouse Delta | Right Stick | Value (`Vector2`) | `S002` |
| `Gameplay` | `Jump` | `Space` | `Button South (A/X)` | Button (Press + `0.10s` buffer) | `S002` |
| `Gameplay` | `Sprint` | `Left Shift` | `Left Stick Press` | Hold / Toggle (Option) | `S002` |
| `Gameplay` | `Crouch` | `C` / `Left Ctrl` | `Button East (B/O)` | Toggle / Hold (Option) | `S002` |
| `Gameplay` | `Fire` | `Mouse Left` | `Right Trigger (RT)` | Hold / Semi-Auto | `S002/S005` |
| `Gameplay` | `AimDownSights` | `Mouse Right` | `Left Trigger (LT)` | Hold / Toggle (Option) | `S005` |
| `Gameplay` | `Reload` | `R` | `Button West (X/Sq)` | Press (5-stage stateful) | `S006` |
| `Gameplay` | `WeaponSlot1` | `1` | D-Pad Left | Press | `S002` |
| `Gameplay` | `WeaponSlot2` | `2` | D-Pad Right | Press | `S002` |
| `Gameplay` | `WeaponSwapNext` | `Q` / `Mouse Scroll` | `Button North (Y/Tri)` | Press | `S002` |
| `Gameplay` | `QuickMelee` | `V` | `Right Stick Press` | Press (`CrowbarLowPoly`) | `S009` |
| `Gameplay` | `InteractRevive` | `E` | `Button West (Hold)` | Tap (Station) / Hold (Revive) | `S002/S028` |
| `Gameplay` | `BarricadeRepair` | `F` | `Button West (Near Window)` | Hold (`1.0s`/plank) | `S002/S017` |
| `Gameplay` | `BandageBleed` | `H` | `D-Pad Down` | Hold (`1.5s`) | `S017` |
| `Gameplay` | `ThrowEquipment` | `G` | `Right Bumper (RB)` | Press (Frag/Molotov/Decoy) | `S016/S017` |
| `Gameplay` | `PingWheel` | `Middle Mouse` | `Left Bumper (LB)` | Tap (Context) / Hold (6-Way) | `S035` |
| `Gameplay` | `ToggleFlashlight` | `L` | `D-Pad Up` | Press | `S002/S033` |
| `Gameplay` | `Scoreboard` | `Tab` | `Select / View` | Hold | `S034` |
| `UI` | `PauseMenu` | `Esc` | `Start / Menu` | Press (Solo freezes `timeScale`) | `S034/S037` |

---

## 3. Camera, FOV, ADS & Recoil Ergonomics

- **Field of View:** User-configurable `75°–105°` (Default `90°`). Sprint adds a subtle `+4°` FOV kick (clamped at `108°`); ADS narrows FOV by `0.78x–0.88x` depending on optic.
- **ADS Transition:** `0.14 s` (Pistol/SMG) to `0.24 s` (Carbine/DMR/Shotgun). `DeadEye` Perk accelerates ADS transition by **`30%`** (`0.70x` duration).
- **Hit Flinch & Shake:** Zombie melee impacts apply a brief `0.12 s` damped camera roll/pitch impulse that NEVER locks aim input. Enabling **Reduced Camera Shake** (`REQ-UI-001`) scales all camera shake/flinch amplitudes to `20%` while preserving directional damage vignette indicators.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public readonly struct CoopMovementInputFrame
    {
        public readonly uint ClientTick;
        public readonly float MoveX;           // [-1, 1]
        public readonly float MoveY;           // [-1, 1]
        public readonly float YawDegrees;      // [0, 360)
        public readonly float PitchDegrees;    // [-89, 89]
        public readonly byte ActionFlags;      // Bit0:Jump, Bit1:Sprint, Bit2:Crouch, Bit3:ADS, Bit4:Fire
        public readonly float DeltaTime;       // Fixed 1/30s (0.03333f)

        public bool JumpPressed => (ActionFlags & 0x01) != 0;
        public bool SprintHeld  => (ActionFlags & 0x02) != 0;
        public bool CrouchHeld  => (ActionFlags & 0x04) != 0;
        public bool AdsHeld     => (ActionFlags & 0x08) != 0;
    }

    public readonly struct CoopPredictedState
    {
        public readonly uint Tick;
        public readonly float PosX, PosY, PosZ;
        public readonly float VelX, VelY, VelZ;
        public readonly float Stamina;
        public readonly bool IsGrounded;
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopMovementInputFrame / CoopPredictionBuffer` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPlayerController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `PlayerInputReader / FirstPersonLook / PlayerLocomotionPresenter` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopPlayerPredictionTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Client-Side Prediction (CSP) & Reconciliation Pipeline (`S022`)
1. **Zero-Latency Local Simulation:** Every `FixedUpdate` / `30 Hz` network tick, the local client records `CoopMovementInputFrame` into a `64`-slot ring buffer (`~2.1 s` history), immediately applies kinematic simulation to its `CharacterController`, and sends the compressed input frame to the Host.
2. **Host Validation:** Host simulates player movement authoritatively (validating max velocity against `Overdrive` Perk multiplier + `1.08x` tolerance margin to prevent speedhacks without false positives on stairs) and broadcasts authoritative quantized positions in the `30 Hz` `CoopSnapshotCodec` packet (`11 B` per player).
3. **Smooth Reconciliation:** When the client receives Host state for `AckTick`:
   - Compare authoritative `Pos` vs. historical `CoopPredictedState[AckTick % 64].Pos`.
   - If Euclidean error `< 0.08 m`: ignore (within quantization epsilon `~0.0049 m`).
   - If error is `0.08 m – 2.50 m`: snap simulation root to Host state, replay all buffered inputs from `AckTick + 1` to `CurrentTick`, and interpolate the visual camera root over `0.08 s` to eliminate jitter.
   - If error `> 2.50 m` (e.g., teleport/respawn/hard desync): hard snap immediately.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Default Value | Hard Bounds | Notes |
|---|---|---:|---|---|
| `BL-CZ-MOV-01` | `BaseWalkSpeed` | `4.60 m/s` | `4.0 – 5.2` | Faster than `Shambler` (`1.8`) and `ArmoredRiot` (`2.6`) |
| `BL-CZ-MOV-02` | `TacticalSprintSpeed` | `7.20 m/s` | `6.5 – 8.0` | Outpaces `Runner` (`5.8`) and `Stalker` (`6.1`) |
| `BL-CZ-MOV-03` | `StrafeBackpedalScale` | `0.85x` | `0.75 – 0.95` | Allows kiting while firing backward |
| `BL-CZ-MOV-04` | `OverdriveSpeedBonus` | `+12%` (`1.12x`) | `1.08 – 1.18` | Applies to Walk, Strafe, and Sprint |
| `BL-CZ-MOV-05` | `OverdriveStaminaRegen` | `+40%` (`1.40x`) | `1.25 – 1.60` | Accelerates kiting recovery |
| `BL-CZ-MOV-06` | `StaminaMax / Drain / Regen` | `100 / 18/s / 22/s` | — | `0.6s` regen delay after exhaustion |
| `BL-CZ-MOV-07` | `JumpBuffer / CoyoteTime` | `0.10 s / 0.10 s` | `0.05 – 0.15` | Forgiving jump feel on uneven curbs |
| `BL-CZ-MOV-08` | `CspReconcileThreshold` | `0.08 m` | `0.05 – 0.15` | Prevents micro-jitter from `QuantizedPosition16` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Behavior | Failure Mode Prevented |
|---|---|---|
| **Alt-Tab / Window Focus Loss** | `PlayerInputReader` clears held buttons (`Fire`, `Sprint`, `Move`) via `OnApplicationFocus(false)` | Prevents stuck auto-fire or walking off ledges |
| **Input Device Hot-Swap (KBM ↔ Gamepad)** | `PlayerInput.onControlsChanged` dynamically updates `kenney_input-prompts_1.5` glyphs on HUD | Zero stale `[E]` icons when playing on controller |
| **Sprint Pressed While Reloading** | Cancels reload cleanly while **preserving current reload stage** (`Stage2_MagOut` / `Stage3_MagIn`) | Prevents frustrating full reload resets during emergency kite |
| **Crouch Under Low Clearance** | Standing blocked if ceiling spherecast (`0.35 m` radius) hits geometry within `1.85 m` | Eliminates camera clipping into ceiling colliders |
| **Packet Loss Burst (`10%` drop for `500 ms`)** | Client continues predicting; Host duplicates last valid movement direction capped at `200 ms`, then zeroes velocity | Prevents infinite rubber-band teleporting into zombie packs |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Footsteps (`FootstepAudioPresenter`):** Surface-tagged (`Concrete`, `WetAsphalt`, `Wood`, `MetalGrate`) interval footsteps scaled by velocity (`Walk 0.48s`, `Sprint 0.31s`, `Crouch 0.65s`). Low priority on `ProductionAudio` bus so footsteps never mask *Runner* breathing (`REQ-ART-003`).
- **Stamina Exhaustion:** Subtle heavy-breath audio cue when stamina drops `< 15%`; no intrusive tunnel-vision blur that obscures night threats (`REQ-ENV-001`).
- **UI Rebinding & Presets:** Full KBM rebinding saved to local JSON; Toggle vs. Hold options for `Sprint`, `Crouch`, and `ADS`; independent Horizontal/Vertical mouse sensitivity and ADS sensitivity multiplier (`0.3x – 1.5x`).

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `INP-T01` | Bucket A | `python3 Tools/cz-s002-verify.py static-audit` | `0` `UnityEngine.Input.` tokens; `activeInputHandler: 1` |
| `INP-T02` | Bucket B | PlayMode: Hold Sprint for `6s`, release, verify regen | Stamina drains `100 → 0` in `5.55s ± 0.1s`, regenerates after `0.6s` |
| `INP-T03` | Bucket B | PlayMode: Kiting circle in `CZ_Arena_AshCreek` with `Overdrive` | Measured velocity = `8.06 m/s ± 0.05` |
| `INP-T04` | Bucket C | MPPM 4P (`150 ms` RTT, `2%` loss): rapid WASD zig-zag + jump | Local feel instant; remote client tracks within `0.15 m`; zero rubber-band snaps |
| `INP-T05` | Bucket D | Windows Retail: Focus loss + KBM/Gamepad hot-swap | Zero stuck inputs; HUD glyphs swap immediately |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 4 — Arena Interactables & Conflict Priority

> *Source Specification:* `02_Game_Design/02_Arena_Interactables.md`

# Arena Interactables, Conflict Priority Arbitration & Station Contracts

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies all 9 interactive arena stations, the deterministic Prompt=Authority equivalence rule (`REQ-INT-001`), interaction conflict priority hierarchy (`Revive > Power-Up > Barricade > Station`), and idempotent Host RPC validation.

---

## 1. Prompt = Authority Equivalence & Priority Arbitration (`REQ-INT-001`)

A classic multiplayer frustration is seeing `[E] Buy Perk` on the HUD only for the server to silently reject the press due to range or line-of-sight mismatch. Project: Last Signal enforces **1:1 Prompt-to-Authority Parity**:
- Both the client's `CoopInteractionSensor` and the Host's `ValidateInteraction()` call the **same pure geometry & eligibility predicates** (`MaxInteractDistance = 2.65 m`, `ReviveDistance = 2.50 m`, `ViewConeDot >= 0.75`, unobstructed LOS raycast on `Environment` layer).
- If a station is ineligible (e.g., `powerOnline == false` or `SP < cost`), the HUD STILL renders a clear disabled reason prompt (`[REQUIRES FACILITY POWER]` or `[NEED 1500 SP]`) so players never wonder if `[E]` is broken.

### 1.1 Deterministic Conflict Priority Stack
When multiple interactables overlap within `2.65 m` of the player's camera cone, `CoopInteractionSensor` sorts candidates strictly by **Priority Tier** first, then smallest angle to crosshair:

```mermaid
flowchart TD
    Scan["OverlapSphereNonAlloc (2.65m)"] --> P1{"Tier 1: Downed Teammate<br/>within 2.5m? (Hold E)"}
    P1 -->|Yes| SelRevive["Lock Target: REVIVE<br/>(Blocks Barricade & Stations)"]
    P1 -->|No| P2{"Tier 2: Power-Up Orb<br/>within pickup radius?"}
    P2 -->|Yes| SelPU["Auto-Collect Power-Up"]
    P2 -->|No| P3{"Tier 3: Window Barricade<br/>missing planks? (Hold F)"}
    P3 -->|Yes| SelBar["Allow [F] Repair Parallel<br/>with [E] Station"]
    P3 -->|No| P4["Tier 4: Highest Dot-Product Station<br/>(Door / WallBuy / Box / Power / Perk / Overclock / Radio / Trap)"]
```

**Dedicated Key Separation:** Binding Barricade Repair to **`F`** (with `E` fallback only when no other station is in focus) guarantees a player never accidentally starts boarding a window while trying to revive a downed teammate or buy a Wall Weapon next to a window.

---

## 2. Complete Specification of All 9 Arena Interactables

| # | Component (`CoopInteractables.cs`) | Input & Hold Time | Cost / Prerequisite | Authoritative State Mutation |
|---:|---|---|---|---|
| 1 | **`CoopZoneDoorInteractable`** | Tap `E` (`0.0s`) | `750 / 1000 / 1250 / 1500 / 2000 SP` | Disables door blocker/NavMeshObstacle, unlocks target `ZoneId`, activates exterior window spawn nodes in new zone. |
| 2 | **`CoopWallBuyInteractable`** | Tap `E` (`0.0s`) | Full weapon price (`750–2000 SP`) or `50%` ammo refill (`50%` if Overclocked: `1500/2500/4000 SP`) | Calls `CoopWeaponLoadout.EquipOrBuyWeapon`; refills full reserve + mag if already owned. |
| 3 | **`CoopSupplyBoxInteractable`** | Tap `E` (`0.0s`) | `950 SP`; box state == `Idle` | Locks box to roller for `3.5s` cycle + `8.0s` claim window; `CoopSupplyBoxService.TryRollBox` excludes owned 2 slots, `12%` Wonder weight; relocates after `5–8` uses. |
| 4 | **`CoopBarricadeInteractable`** | Hold `F` (`0.95s/plank`, `0.57s` w/ `QuickHands`) | `Planks < 6` | Increments plank `0..6`; awards `+15 SP` up to `BarricadeWaveSpCap = 150 SP/wave` (`REQ-ECO-001`). |
| 5 | **`CoopPowerGeneratorInteractable`** | Tap `E` (`0.0s`) | `1500 SP`; `powerOnline == false` | Flips global `powerOnline = true`; enables all 6 Perks, Overclock Bench, Traps, Relay Step 2, and cyan floodlights. |
| 6 | **`CoopPerkMachineInteractable`** | Tap `E` (`0.0s`) | `1500–2500 SP`; `powerOnline == true`; `!HasPerk`; `Perks.Count < MaxPerkSlots` | Grants `PerkType` (`VanguardRig`, `QuickHands`, `FieldMedic`, `Overdrive`, `HollowPoint`, `DeadEye`); plays `1.6s` drink/inject animation. |
| 7 | **`CoopOverclockBenchInteractable`** | Tap `E` (Opens quick radial/tab UI) | `powerOnline == true`; `SP + Salvage` | Upgrades active weapon `Tier I/II/III`, sockets `AmmoModType`, replenishes Armor (`50 Salvage`), Tactical/Lethal (`50 Salvage`), or Solo Self-Revive (`150 Salvage`). |
| 8 | **`CoopExfilRadioInteractable`** | Tap `E` (`0.0s`) | Relay Steps 1–2 Complete & `CurrentWave >= 15` | Initiates Squad Exfil Vote (`15s`); majority starts `90s` `ExfilSiege`; otherwise continues `EndlessMode`. |
| 9 | **`Downed Teammate Revive`** | Hold `E` (`4.0s`, `2.0s` w/ `FieldMedic`) | Target `IsDowned == true`, distance `<= 2.5 m` | Restores target to `100 HP` (or `175` w/ `VanguardRig`), `1.5s` invulnerability, awards reviver `+150 SP`. |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum InteractPriority : byte
    {
        ReviveTeammate = 100,
        PowerUpOrb     = 90,
        Barricade      = 60,
        ArenaStation   = 50
    }

    public readonly struct InteractPromptState
    {
        public readonly bool IsVisible;
        public readonly bool CanExecute;
        public readonly InteractPriority Priority;
        public readonly int StationNetworkId;
        public readonly int CostSp;
        public readonly int CostSalvage;
        public readonly string LocalizationKey; // Zero-alloc key lookup
    }

    public interface ICoopInteractable
    {
        int StationId { get; }
        InteractPriority Priority { get; }
        float MaxRangeMeters { get; }
        InteractPromptState EvaluateForPlayer(int playerSlot, in PlayerMatchSnapshot state, bool powerOnline);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow / CoopSupplyBoxService` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopInteractables.cs / CoopInteractionSensor.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Interaction/` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopInteractablePriorityTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Idempotent Station RPC & Race-Condition Protection (`S026–S027`)
1. **Simultaneous Click Race (e.g., 2 Players Buy Same Zone Door or Roll Same Supply Box):**
   - Both clients send `StationInteractCmd(CommandId, StationId, ActionSubType)` to Host.
   - Host processes commands sequentially on the main simulation thread.
   - First command succeeds: `CoopEconomyEscrow.SpendSignalPoints` deducts `SP`, flips `Door.IsOpen = true` (or `SupplyBox.State = Rolling`), and broadcasts `StationStateChangedRpc`.
   - Second command arrives 1 tick later: `Door.IsOpen` is already `true` → Host returns `TransactionStatus.InvalidState`, deducts **`0 SP`**, and plays a subtle denied tick on the second client.
2. **Duplicate Packet Retransmission:** If the same `CommandId(PlayerSlot, Sequence)` arrives twice due to transport retry, `CoopEconomyEscrow` returns `TransactionStatus.DuplicateCommand` with zero double charge.
3. **Late-Join Sync (`D-003`):** All persistent station states (`ZoneDoorsOpenedBitmask`, `PowerOnline`, `BarricadePlanks[24]`, `ActiveSupplyBoxAnchorIndex`) replicate via `NetworkVariable` so Wave 2–3 late-joiners immediately see exact arena state.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Governing Rule |
|---|---|---:|---|
| `BL-CZ-INT-01` | `StationInteractRange` | `2.65 m` | Identical on Client sensor and Host validator |
| `BL-CZ-INT-02` | `ReviveInteractRange` | `2.50 m` | Allows slight strafing around downed body |
| `BL-CZ-INT-03` | `SupplyBoxRollDuration` | `3.50 s` | Visual weapon cycle before claimable |
| `BL-CZ-INT-04` | `SupplyBoxClaimWindow` | `8.00 s` | Unclaimed weapon sinks back into box |
| `BL-CZ-INT-05` | `SupplyBoxRelocateRange` | `5–8 rolls` | Moves to another unlocked zone anchor; refunds `950 SP` on move trigger |
| `BL-CZ-INT-06` | `BarricadeRepairTime` | `0.95 s / plank` | `0.57 s` with `QuickHands` (`0.60x`) |
| `BL-CZ-INT-07` | `ArenaTrapCost / Active / Cooldown` | `1000 SP / 18s / 45s` | Requires `powerOnline == true` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Resolution |
|---|---|
| **Player downed directly next to a broken window** | Tier 1 (`ReviveTeammate`, `E`) strictly overrides Tier 3 (`Barricade`, `F`); teammates never board planks instead of reviving. |
| **Supply Box roller disconnects mid-roll** | Box immediately transitions from `Rolling/Claimable` back to `Idle` on `OnPlayerDisconnected`; zero permanent lock. |
| **Player walks out of range while holding Revive (`E`)** | Progress pauses for `0.25s` grace; if distance `> 2.75 m` or line-of-sight broken, revive cancels cleanly and target bleedout resumes. |
| **Overclock Bench opened while attacked by zombie** | Receiving damage closes the compact Overclock overlay only if player presses `Esc` or moves `> 3.0 m` away; player can still move/cancel instantaneously with zero input trap. |
| **Door opened while zombie is outside its zone** | NavMeshObstacle carves cleanly; newly unlocked zone's spawn nodes enter `CoopSpawnNodeSelector` active pool on next spawn tick. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Diegetic Affordances:** Every station emits a distinct Cold Night accent glow (Wall Buy = amber chalk `#D99B26`; Power On = cyan `#38BDF8`; Overclock = magenta `#C044E5`; Exfil = green `#2EC770`).
- **Audio Cues (`ProductionAudio`):** Cash-register/signal-chime on purchase, metallic lock-clank on door breach, heavy diesel turbine spin-up on Power Generator activation, wooden hammer thud on barricade planks, unmistakable sci-fi jingle on Mystery Supply Box roll.
- **HUD Prompt:** Centered lower-middle compact pill showing `Kenney Input Prompt` icon + action verb + exact `SP`/`Salvage` cost (red text when insufficient funds).

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `INT-T01` | Bucket A | `CoopEconomyEscrowTests`: Submit identical `CommandId` twice | First `Success`, second `DuplicateCommand`; SP deducted once |
| `INT-T02` | Bucket B | PlayMode: Place Downed dummy next to `0/6` Barricade | Sensor selects `ReviveTeammate` (`E`) 100% of frames |
| `INT-T03` | Bucket B | PlayMode: Attempt Perk purchase with `powerOnline == false` | Rejected; HUD displays `[REQUIRES FACILITY POWER]` |
| `INT-T04` | Bucket C | MPPM 4P: 4 clients press `E` on same `750 SP` Zone Door on same tick | Exactly 1 client charged `750 SP`; door opens for all 4 |
| `INT-T05` | Bucket C | MPPM 4P: Roller disconnects while Supply Box is cycling | Box returns to `Idle` within `0.5s`; other players can roll |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 5 — 2-Slot Weapon Loadout & Tactical Equipment

> *Source Specification:* `02_Game_Design/03_Weapon_Loadout_and_Equipment.md`

# Classic 2-Slot Weapon Loadout, Melee & Tactical Equipment Architecture

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the fixed tactical slot model (`CoopWeaponLoadoutDomain`), weapon replacement and ammo-refill rules, dedicated `CrowbarLowPoly` melee slot, Tactical/Lethal equipment economy, shared Relay quest items, and cosmetic-only Armory customization.

---

## 1. Fixed Tactical Slot Model (`ADR-005`)

To sustain relentless round-based combat pacing, players NEVER open a grid inventory or manage carry weight. Every player spawns with an identical, deterministic slot structure managed by Pure C# `CoopWeaponLoadout`:

| Slot Category | Capacity | Starting Item (`D-006`) | Replacement / Refill Rule |
|---|---|---|---|
| **Primary / Secondary Firearms (`Slot 0` & `Slot 1`)** | `MaxWeaponSlots = 2` | `Slot 0`: `wpn_m9_9mm` (`15/120`); `Slot 1`: Empty | If `Slot 1` is empty, new weapon fills `Slot 1` and becomes active. If both slots are full, new weapon replaces `ActiveSlotIndex`. Buying an already-owned weapon refills magazine + reserve (`RefillFullAmmo`). |
| **Dedicated Melee Slot** | `1` Fixed | `CrowbarLowPoly` | Always available via Quick-Melee (`V`); never consumes a firearm slot; melee kills award `+130 SP`. |
| **Lethal Equipment Slot** | `Max 2` charges | `2x` Frag Grenade | Replenished via Max Ammo drop or Overclock Bench (`50 Salvage` for Frag or Molotov). |
| **Tactical Equipment Slot** | `Max 2` charges | `0` (`1` on craft) | **Noise Decoy** (`18 m` radius, `6s` zombie lure via `GameplayNoiseSystem`, `75 Salvage`). |
| **Field Perk Slots** | `4` Base (`6` Expanded) | `0` | Acquired at powered Perk Machines; expanded to `6` via Secret Easter Egg (`S058`). |
| **Shared Squad Quest Items** | Team-wide flags | `0` | Relay calibration fuses/keys are team-shared; never lost if carrier bleeds out (`REQ-VIS-002`). |

### 1.1 Weapon Acquisition Decision Flow
```mermaid
flowchart TD
    Buy["Player Acquires Weapon W<br/>(Wall Buy or Supply Box)"] --> Owned{"Already Owns W<br/>in Slot 0 or Slot 1?"}
    Owned -->|Yes| Refill["RefillFullAmmo(slot)<br/>(Preserve Overclock Tier & Ammo Mod)"]
    Owned -->|No| Empty{"Is Slot 1 Empty?"}
    Empty -->|Yes| Fill1["Assign Slot 1 = W<br/>Set ActiveSlotIndex = 1"]
    Empty -->|No| Replace["Replace ActiveSlotIndex with W<br/>(Reset Overclock=Tier0, AmmoMod=None)"]
```

---

## 2. Tactical & Lethal Equipment Specifications (`S016–S017`)

| Equipment | Slot | Cost (`Salvage`) | Max Carry | Gameplay Effect & Counters |
|---|---|---:|---:|---|
| **Frag Grenade** | Lethal | `50` | `2` | `3.0s` cookable fuse, `5.5 m` blast radius (`260` center damage), high leg-dismemberment impulse (reliable **Crawler** generator). |
| **Molotov Cocktail** | Lethal | `50` | `2` | Shatters on impact into `4.0 m` fire pool lasting `7.0s` (`45 DPS` + burn DoT), ideal for sealing breached windows or bottlenecks. |
| **Noise Decoy** | Tactical | `75` | `2` | Emits `GameplayNoiseEvent` (`18 m` radius, `6.0s` duration); pulls all non-Boss zombies away from downed teammates or Relay nodes (`REQ-AI-001`), detonates for `120` AoE damage at `6.0s`. |

---

## 3. Armory Cosmetics & Zero-P2W Rule (`ADR-007`)

Players customize optic reticles, low-poly weapon camos, and charm tags in the Lobby **Armory** backed by `MetaProfileStore` (`WeaponMastery`).
- **Strictly Cosmetic:** Armory selections alter visual materials/optics ONLY — zero damage, fire rate, reload speed, or ammo capacity bonuses.
- **Persistent ID Binding (`REQ-DAT-001`):** Preferences bind to immutable string `WeaponId` (e.g., `wpn_ar556_carbine`) and apply automatically whenever that weapon is purchased from a Wall Buy or rolled from the Mystery Supply Box.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum EquipOutcome : byte
    {
        EquippedIntoEmptySlot,
        ReplacedActiveSlot,
        RefilledExistingWeapon,
        RejectedInvalidWeapon
    }

    public sealed class WeaponSlotState
    {
        public string WeaponId { get; set; }
        public int MagAmmo { get; set; }
        public int ReserveAmmo { get; set; }
        public OverclockTier Overclock { get; set; }
        public AmmoModType AmmoMod { get; set; }
        public byte ReloadStage { get; set; } // 0..4 preserved across sprint/melee interrupts
    }

    public sealed class CoopWeaponLoadout
    {
        public const int MaxWeaponSlots = 2;
        public int ActiveSlotIndex { get; private set; }
        public WeaponSlotState[] Slots { get; } = new WeaponSlotState[MaxWeaponSlots];
        public EquipOutcome EquipOrBuyWeapon(WeaponSpec spec);
        public void GrantMaxAmmo(BalanceCatalog catalog);
        public float GetEffectiveDamage(BalanceCatalog catalog, bool isHeadshot, bool hasHollowPoint);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopWeaponLoadoutDomain.cs / CoopWeaponLoadout` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPlayerController.cs / WeaponRuntimeAdapter.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Combat/PlayerCombatController.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopWeaponLoadoutTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Loadout Replication & Anti-Desync
- **Slot State Authority:** Host owns canonical `CoopWeaponLoadout` per `MatchPlayerId` (`0..3`).
- **Weapon Swap (`1`/`2`/`Q`):** Client predicts swap animation immediately (`0.38s`, `0.23s` with `QuickHands`) and transmits `SwitchWeaponSlotCmd(slotIndex)`. Host validates slot is non-empty and replicates active `WeaponId` + `OverclockTier` byte to remote clients for 3P weapon mesh rendering.
- **Max Ammo Sync:** When any player touches a `Max Ammo` orb, Host invokes `GrantMaxAmmo()` on all living players' `CoopWeaponLoadout` instances and pushes a single `SquadAmmoRefillRpc` so HUD counters snap to full simultaneously.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-LDT-01` | `MaxWeaponSlots` | `2` | Hard constant (`ADR-005`) |
| `BL-CZ-LDT-02` | `WeaponSwapDuration` | `0.38 s` | `0.23 s` with `QuickHands` (`0.60x`) |
| `BL-CZ-LDT-03` | `FragDamage / Radius / Fuse` | `260 / 5.5 m / 3.0 s` | Scales `+10%` per 5 waves to stay viable |
| `BL-CZ-LDT-04` | `MolotovDps / Duration / Radius` | `45/s / 7.0 s / 4.0 m` | Does not damage teammates (`D-005`) |
| `BL-CZ-LDT-05` | `NoiseDecoyRadius / Duration` | `18.0 m / 6.0 s` | Ignored by `SignalHusk` Boss |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player buys same Wall Weapon that is currently Overclock Tier II** | Triggers `RefilledExistingWeapon` — preserves `Tier II` and `AmmoMod`; never downgrades weapon to Tier 0. |
| **Player enters Downed state with two heavy rifles** | Temporarily stows Slot 0/1 and equips fallback `M9 Tact-9mm` (`15/45` downed reserve); restores original Slot 0/1 upon revive. |
| **Player throws Noise Decoy outside NavMesh bounds** | `NavMesh.SamplePosition` clamps lure target within `3.0 m`; if unreachable, decoy still detonates without stranding zombies. |
| **Rapid scroll-wheel spam between Slot 0 and Slot 1** | Input debounced (`0.12s`); swap animation cancels cleanly without corrupting `ActiveSlotIndex` or reload stage. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Weapon Panel (Bottom-Right):** Active weapon name, Overclock badge (`T1/T2/T3` magenta glow), Ammo Mod icon (`Flame/Snowflake/Bolt/ShieldBreak`), large `Mag / Reserve` numerals, secondary stowed weapon silhouette, and compact Frag/Decoy counters.
- **Audio:** Distinct draw/holster Foley per weapon class; metallic pin-pull + beep cadence on `Noise Decoy` that accelerates during final `1.5s`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `LDT-T01` | Bucket A | `CoopWeaponLoadoutTests`: Buy 2nd weapon, then 3rd weapon | 2nd fills Slot 1; 3rd replaces active slot; `MaxWeaponSlots == 2` |
| `LDT-T02` | Bucket A | `CoopWeaponLoadoutTests`: Buy already-owned Overclock T2 weapon | Ammo refilled to `1.5x` T2 cap; Overclock T2 & AmmoMod preserved |
| `LDT-T03` | Bucket B | PlayMode: Throw `Noise Decoy` near 10 `Shamblers` + 1 `SignalHusk` | All 10 `Shamblers` divert for `6.0s`; `SignalHusk` ignores decoy |
| `LDT-T04` | Bucket C | MPPM 4P: Player swaps weapon while downed & revived | Downed uses `M9`; revived restores exact Slot 0/1 + ammo counts |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 6 — Dual-Currency Economy, Supply Box & Power-Ups

> *Source Specification:* `02_Game_Design/04_Arena_Economy_and_PowerUps.md`

# Dual-Currency Arena Economy (SP + Salvage), Supply Box & Power-Up Pity Pool

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Defines the Host-authoritative dual-currency economy (`Signal Points` + `Salvage`), idempotent `CoopEconomyEscrow` transaction rules, `950 SP` Mystery Supply Box RNG, and the 5 squad-wide Power-Up orbs governed by a shuffle-bag pity pool (`REQ-ECO-002`).

---

## 1. Dual-Currency Economic Design (`SP` vs. `Salvage`)

Separating **Signal Points (`SP`)** from **Salvage** eliminates the late-game inflation problem where a single currency trivializes either map doors or weapon upgrades:
- **Signal Points (`SP`):** Earned constantly through combat precision (`+10` hit, `+100` headshot, `+130` melee) and teamwork (`+150` revive, `+15` barricade plank). Spent on spatial progression (**Zone Doors**, **Facility Power**), **Wall Buys**, **Mystery Supply Box (`950 SP`)**, **6 Field Perks**, and **Arena Traps (`1000 SP`)**.
- **Salvage:** Dropped physically by slain zombies (`20%–100%` chance based on archetype) and awarded on Blackout clears (`+100`). Spent exclusively at the **Overclock Bench** on weapon scaling (**Overclock T1–T3**), **Signal Ammo Mods (`60`)**, **Armor Plates (`50`)**, **Tactical/Lethal gear (`50–75`)**, and **Solo Self-Revive (`150`)**.

### 1.1 Earning & Spending Ledger (`BL-CZ-ECO`)
| Action | `SP` Delta (`2x` w/ Double Signal) | `Salvage` Delta | Authority / Cap Rule |
|---|---:|---:|---|
| Bullet Hit (Non-Lethal) | `+10 SP` | `0` | `CoopEconomyEscrow.AwardSignalPoints` |
| Body Kill (`Shambler / Runner / Stalker / Howler / ArmoredRiot`) | `+60 / +70 / +80 / +90 / +110 SP` | `20%–50%` (`+10..+20`) | Archetype table (`BalanceCatalog`) |
| Critical Headshot Kill | `+100 SP` (`+40` over Shambler base) | Archetype drop | `HeadshotKill` enum |
| Melee Kill (`CrowbarLowPoly`) | `+130 SP` | Archetype drop | Rewards high-risk early-wave SP farming |
| `SignalHusk` Boss Kill | `+500 SP` (Killer) + `+200 SP` (Assist) | `100%` (`+75` squad) | Shared boss reward |
| Window Barricade Repair | `+15 SP / plank` | `0` | Hard cap `150 SP / player / wave` (`REQ-ECO-001`) |
| Revive Downed Teammate | `+150 SP` | `0` | Awarded on completion (`S028`) |
| Blackout Wave Clear (`W5, 10, 15...`) | `0` | `+100 Salvage` (Squad) | Plus automatic squad-wide **Max Ammo** |
| Relay Node Defense (`20s` × 3) | `+500 SP` (Squad per node) | `+25 Salvage` (Squad) | Awarded on node lock (`S031`) |

---

## 2. Mystery Supply Drop Box (`950 SP` — `CoopSupplyBoxService`)

1. **Idempotent Charge:** Deducts `950 SP` via `CoopEconomyEscrow.SpendSignalPoints(cmdId, slot, 950)`.
2. **Duplicate Exclusion:** Any `WeaponId` currently held in the roller's `Slot 0` or `Slot 1` is stripped from the roll table.
3. **Wonder Weapon Weighting:** **`12%` (`WonderWeaponWeight = 0.12f`)** probability to roll **`wpn_arc_disruptor` (`Arc-Relay Disruptor`)** (and `Acoustic Pulse Cannon` in `S057`). Remaining `88%` distributes uniformly across unowned standard weapons.
4. **Relocation ("Teddy/Signal Shift"):** After `5–8` rolls at one anchor, the next roll triggers relocation: refunds `950 SP`, launches an amber/cyan beacon flare, and activates a different unlocked zone's Supply Box anchor after `4.0s`.

---

## 3. Five Squad-Wide Power-Up Orbs & Shuffle-Bag Pity Pool (`REQ-ECO-002`)

| Power-Up Orb | Color / Beacon | Duration | Squad-Wide Effect |
|---|---|---|---|
| **1. `MaxAmmo`** | Electric Blue | Instant | Calls `GrantMaxAmmo()` on all living players (fills both mag + reserve + Lethal/Tactical charges). |
| **2. `DoubleSignal`** | Gold Amber | `30.0 s` | Multiplies all `SP` gains by `2.0x` (stacks with headshots, melee, revives, barricades up to cap). |
| **3. `InstaDismember`** | Crimson Red | `20.0 s` | Any bullet or melee hit instantly kills & dismembers non-Boss zombies (`SignalHusk` takes `2.5x` bonus instead). |
| **4. `Carpenter`** | Emerald Green | Instant | Repairs all arena window barricades to `6/6` planks and awards `+200 SP` to every living player. |
| **5. `PowerSurge`** | Violet Cyan | `20.0 s` | All powered arena traps cost `0 SP` with `0s` cooldown; stamina regen `+100%`. |

### 3.1 Anti-Drought & Anti-Repeat Bag Algorithm (`REQ-ECO-002`)
- **Drop Cadence:** Maximum `4` Power-Up drops per wave (scales to `6` on Wave `15+`). Base drop chance per kill is `3.5%`, escalating by `+0.8%` per kill since last drop (pity ramp guarantees a drop within `~30–40` kills).
- **Shuffle Bag:** All 5 Power-Up types are placed in a shuffled 5-item bag. Each drop pops the next item; when empty, the bag refills and reshuffles, ensuring the first item of the new bag is never identical to the last item of the previous bag. **Result:** Mathematically impossible to get 3+ identical drops in a row or go 20+ minutes without `MaxAmmo`.
- **Orb Lifetime:** `30.0 s` on ground; blinks rapidly during the final `6.0 s` before despawning.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum TransactionStatus : byte
    {
        Success,
        InsufficientFunds,
        DuplicateCommand,
        PrerequisiteNotMet,
        InvalidState
    }

    public enum PowerUpType : byte
    {
        MaxAmmo,
        DoubleSignal,
        InstaDismember,
        Carpenter,
        PowerSurge
    }

    public sealed class CoopPowerUpDropPool
    {
        private readonly System.Random _rng;
        private readonly System.Collections.Generic.List<PowerUpType> _bag = new(5);
        private PowerUpType? _lastDropped;
        private int _killsSinceLastDrop;
        private int _dropsThisWave;

        public bool TryRollDrop(int currentWave, out PowerUpType droppedType);
        public void ResetWaveCounter();
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow.cs / CoopPowerUpDropPool.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPowerUpPickup.cs / CoopSupplyBoxInteractable.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs / CoopPowerUpPityPoolTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Host-Authoritative Economy & Pickup Sync
- **Zero Client Trust:** Clients NEVER compute or submit their own `SP` or `Salvage` totals. Host updates `PlayerMatchLedger` and replicates deltas via reliable RPC + periodic ledger reconciliation on wave transition.
- **Power-Up Pickup:** Host runs sphere trigger overlap (`1.35 m` pickup radius) for all living players. First player touching the orb consumes it; Host broadcasts `PowerUpActivatedRpc(PowerUpType, serverEndTick)` so all 4 clients synchronize countdown timers identically even at `150 ms` ping.
- **Salvage Pickups:** Physical low-poly Salvage crates auto-magnetize within `2.5 m` and are **per-player or shared** (configurable; default **Shared `+Salvage` to squad** on boss/Blackout, **Individual pickup** on regular drops to encourage active kiting movement).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-ECO-01` | `StartingSignalPoints` | `500 SP` | Immediate ammo/economy cushion |
| `BL-CZ-ECO-02` | `BarricadePlankSp / WaveCap` | `+15 SP / 150 SP` | Max 10 rewarded planks per wave (`REQ-ECO-001`) |
| `BL-CZ-ECO-03` | `SupplyBoxCost / WonderWeight` | `950 SP / 0.12` | `12%` Wonder Weapon weight |
| `BL-CZ-ECO-04` | `PowerUpBaseChance / PityStep` | `3.5% / +0.8%/kill` | Guaranteed drop rhythm (`REQ-ECO-002`) |
| `BL-CZ-ECO-05` | `PowerUpOrbLifetime` | `30.0 s` | Final `6.0 s` rapid blink |
| `BL-CZ-ECO-06` | `DoubleSignal / InstaDismember / PowerSurge` | `30s / 20s / 20s` | Refreshing active timer resets to full duration |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Power-Up spawns outside playable perimeter (e.g., zombie shot through window)** | Spawn position clamps to nearest interior NavMesh point within `2.5 m`, or suppresses drop if zombie died outside window boundary (`!zombie.HasEnteredArena`). |
| **Two players touch `DoubleSignal` orb simultaneously** | Host consumes orb once (`_isConsumed = true`), triggers single `30s` buff; never double-spawns effects. |
| **Player picks up `DoubleSignal` while already active** | Extends timer back to full `30.0 s` (does not stack to `4x SP`). |
| **Player disconnects with `12,000 SP`** | Currency is individual (`PlayerMatchLedger`), never transferred to prevent disconnect-farming exploits; wave count scales down via `REQ-NET-002`. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Power-Up Visuals:** Spinning translucent low-poly orb with vertical light pillar (`1.8 m`) visible across dark courtyards.
- **Audio Announcer:** Crisp tactical radio voice/chime per Power-Up (`Max Ammo`, `Double Signal`, `Insta-Dismember`, `Carpenter`, `Power Surge`).
- **HUD Timers:** Bottom-center glowing icons with radial countdown sweep; blinks in final `5s`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `ECO-T01` | Bucket A | `CoopEconomyEscrowTests`: Repair 15 planks in Wave 1 | First 10 planks award `+15 SP` (`150 SP`); planks 11–15 award `0 SP` |
| `ECO-T02` | Bucket A | `CoopPowerUpPityPoolTests`: Simulate 10,000 drops | Max consecutive identical drops `<= 1`; each type within `19%–21%` |
| `ECO-T03` | Bucket B | PlayMode: Kill zombie outside window before crossing threshold | Zero unreachable Power-Ups spawned outside arena |
| `ECO-T04` | Bucket C | MPPM 4P: Activate `MaxAmmo` & `DoubleSignal` at `120 ms` ping | All 4 clients refill ammo and display synchronized `30s` timer |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 7 — Health, Armor Plates, Bleeding & 45s Revive

> *Source Specification:* `02_Game_Design/05_Health_Armor_and_Revive.md`

# Health Regeneration, Armor Plates, Tactical Bleeding & 45s Downed/Revive System

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the three-layer combat survivability stack (HP + 50% melee-absorbing Armor Plates + Tactical Bleeding), the 45-second Downed bleedout state with 15s grace + 10s Perk Decay (`REQ-SUR-001`), Solo Self-Revive parity (`REQ-VIS-002`), and Spectator-to-Intermission respawn (`REQ-VIS-004`).

---

## 1. Three-Layer Combat Survivability Stack

| Layer | Range / Capacity | Mitigation & Recovery Mechanics |
|---|---|---|
| **1. Health (`HP`)** | Base `100 HP` (`175 HP` with `VanguardRig`) | Auto-regenerates at **`20 HP/s`** after **`4.5 s`** without taking damage (`3.0 s` with `FieldMedic`), provided player is not actively Bleeding. |
| **2. Armor Plates (`AP`)** | `0 – 100 AP` (Displayed as 2 plates × `50 AP`) | While `AP > 0`, absorbs **`50%`** of all incoming zombie melee damage (`DamageToHP = Raw * 0.5`, `DamageToAP = Raw * 0.5`) AND blocks **Tactical Bleeding** procs. Replenished via zombie plate drops (`+25 AP`) or Overclock Bench (`50 Salvage` for full `100 AP`). |
| **3. Tactical Bleeding (`S017`)** | Binary debuff (`-2 HP/s`) | Triggered only when `AP == 0` by `Runner` (`15%`), `Stalker` (`20%`), `ArmoredRiot` (`10%`), `Howler` (`5%`), or `SignalHusk` (`25%`). Halts natural HP regeneration until closed via `[H]` Bandage (`1.5 s` hold, infinite bandages, slows walk to `0.5x`). |

### 1.1 Exact Damage Resolution Formula
For an incoming attack with raw damage $D_{\text{raw}}$:
$$\text{If } AP > 0: \quad D_{\text{ap}} = \min\big(AP, \; 0.5 \cdot D_{\text{raw}}\big), \quad D_{\text{hp}} = D_{\text{raw}} - D_{\text{ap}}$$
$$\text{If } AP = 0: \quad D_{\text{hp}} = D_{\text{raw}}, \quad P(\text{Bleed}) = P_{\text{archetype}}$$

---

## 2. `45s` Downed State, Perk Decay & Revive Timeline (`REQ-SUR-001`)

```mermaid
gantt
    title 45-Second Downed Bleedout & Perk Decay Timeline
    dateFormat X
    axisFormat %Ss
    section Bleedout
    Grace Window (0 Perks Lost) :active, 0, 15
    Perk Decay #1 (-1 Perk at 15s) :crit, 15, 25
    Perk Decay #2 (-1 Perk at 25s) :crit, 25, 35
    Perk Decay #3 (-1 Perk at 35s) :crit, 35, 45
    section Bleedout End
    Death -> Spectator until Next Wave :milestone, 45, 45
```

1. **Entering Downed State (`HP <= 0`):**
   - Player collapses to crawl stance (`1.1 m/s`), automatically switches to fallback `M9 Tact-9mm` (`15/45` reserve), and starts a **`45.0 s`** bleedout timer.
   - Tactical Bleeding clears automatically upon entering Downed.
2. **Gradual Perk Decay (`PlayerMatchLedger.AdvanceDownedDecay`):**
   - **`0 s – 14.9 s` (Grace Period):** `0` Perks lost — creates intense co-op rescue urgency!
   - **`15.0 s`, `25.0 s`, `35.0 s`:** Loses `1` Perk (LIFO order, newest first) every **`10.0 s`** after grace expires (`DownedGraceBeforeDecaySeconds = 15f`, `DownedPerkDecayIntervalSeconds = 10f`).
3. **Teammate Revive (`E` Hold):**
   - Standard duration **`4.0 s`**; **`2.0 s`** if reviver owns `FieldMedic` (`0.5x`).
   - While being actively revived, the downed player's bleedout timer **pauses** (prevents bleeding out at `98%` revive progress).
   - Completion grants revived player full HP, `0 AP`, **`1.5 s` post-revive invulnerability** (zombies briefly de-aggro), and awards reviver **`+150 SP`**.
4. **Solo Self-Revive (`REQ-VIS-002`):**
   - In 1P Solo, player starts with **`1` Self-Revive** charge and can craft up to `2` additional charges at the Overclock Bench (`150 Salvage` each; max `3` total per match).
   - When `HP == 0` in Solo, player drops to Downed, zombies disperse `6 m` for `5s`, and player holds `E` for `4.0 s` to self-revive (retaining Perks within the `15s` grace window).
5. **Bleedout → Spectator → Next-Wave Respawn (`REQ-VIS-004`):**
   - If `45.0 s` expires, player dies, loses remaining Perks, and enters free-orbit/teammate Spectator Camera.
   - When the surviving squad clears the active wave (`Intermission`), all dead players respawn at the nearest active zone spawn with `M9 Tact-9mm` (`15/120`), `100 HP`, `0 AP`, and `500 SP` floor (never losing earned SP above `500`).
   - If ALL living players are simultaneously Downed/Dead (with `0` active Solo Self-Revives), match transitions immediately to `SquadWipe`.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum PlayerVitalState : byte { Alive, Downed, DeadSpectator }

    public sealed partial class PlayerMatchLedger
    {
        public PlayerVitalState VitalState { get; private set; }
        public float CurrentHp { get; private set; }
        public float MaxHp => HasPerk(PerkType.VanguardRig) ? 175f : 100f;
        public float CurrentArmor { get; private set; }
        public bool IsBleeding { get; private set; }
        public float DownedElapsedSeconds { get; private set; }
        public int SelfReviveCharges { get; private set; }

        public int AdvanceDownedDecay(float deltaSeconds, bool isBeingRevived);
        public void ApplyZombieHit(float rawDamage, float bleedChance, System.Random rng);
        public void CompleteRevive();
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `PlayerMatchLedger.cs (CoopEconomyEscrow.cs)` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPlayerHealthController.cs / CoopReviveController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Authoritative Vitals & Revive Sync (`S028`)
- **Host Authority:** Only Host applies damage, armor mitigation, bleed rolls, downed timers, and Perk decay.
- **State Replication:** `PlayerVitalState`, quantized `HP` (`0–255`), `AP` (`0–100`), `IsBleeding` flag, `DownedRemainingSeconds`, and `ReviveProgress01` sync via `NetworkVariable` + `CoopSnapshotCodec` player flags byte (`Bit0:Downed`, `Bit1:Bleeding`, `Bit2:BeingRevived`).
- **Multi-Reviver Arbitration:** If two teammates hold `E` on the same downed player, Host accepts the first reviver (or speeds up by `1.25x` max) and awards `+150 SP` to the primary reviver without double-paying.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-SUR-01` | `BaseMaxHp / VanguardRigMaxHp` | `100 / 175 HP` | `VanguardRig` costs `2500 SP` |
| `BL-CZ-SUR-02` | `HpRegenDelay / FieldMedicDelay` | `4.5 s / 3.0 s` | Rate `20 HP/s` |
| `BL-CZ-SUR-03` | `ArmorMax / MeleeMitigation` | `100 AP / 50%` | Blocks bleed procs while `AP > 0` |
| `BL-CZ-SUR-04` | `BleedDps / BandageDuration` | `-2 HP/s / 1.5 s` | Hold `[H]` to stop bleeding |
| `BL-CZ-SUR-05` | `DownedBleedoutDuration` | `45.0 s` | Pauses while actively revived |
| `BL-CZ-SUR-06` | `DownedGrace / DecayInterval` | `15.0 s / 10.0 s` | `0` Perks lost in first `15s` (`REQ-SUR-001`) |
| `BL-CZ-SUR-07` | `ReviveDuration / FieldMedic` | `4.0 s / 2.0 s` | `+150 SP` reward + `1.5s` invuln |
| `BL-CZ-SUR-08` | `SoloSelfReviveStart / Max / Cost` | `1 / 3 / 150 Salvage` | Solo parity (`REQ-VIS-002`) |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Last alive player gets downed while reviving another downed player** | Both players are now Downed simultaneously → immediate `SquadWipe` (no deadlock waiting 45s). |
| **Downed player disconnects before bleeding out** | Host removes slot from active squad; re-evaluates `SquadWipe` against remaining connected players (`REQ-NET-002`). |
| **Player loses `VanguardRig` during Perk Decay, then gets revived** | Revived player returns with `100/100 HP` (correctly clamped to new `MaxHp` without `VanguardRig`). |
| **Player takes damage at `0.1s` before Bandage finishes** | Bandage does NOT reset on non-lethal damage, allowing clutch mid-kite bandaging, unless player releases `[H]` or sprints. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Vitals (Bottom-Left):** Clean HP bar (white → red `< 35%`), cyan 2-segment Armor bar above HP, pulsing crimson bleed drop icon with `[H] Bandage` hint, and Squad Member cards showing teammate HP, SP, and urgent pulsing `45s` Downed rings + world-space directional indicator.
- **Audio:** Muffled low-pass heartbeat when `< 30% HP` or Downed; crisp medical injector hiss on revive completion; armor plate crack audio when `AP` hits `0`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `SUR-T01` | Bucket A | `CoopEconomyEscrowTests`: Advance Downed `14.9s`, `15.1s`, `25.1s`, `35.1s` | Perks lost: `0`, `1`, `2`, `3` (`REQ-SUR-001`) |
| `SUR-T02` | Bucket A | `CoopEconomyEscrowTests`: Hit with `40` raw damage at `50 AP` | `HP` reduced by `20`, `AP` reduced by `20`, `IsBleeding == false` |
| `SUR-T03` | Bucket B | PlayMode (1P Solo): Reach `0 HP` with `1` Self-Revive | Zombies disperse; `4.0s` self-revive succeeds; `0` charges left |
| `SUR-T04` | Bucket C | MPPM 4P: Revive downed teammate at `43.0s` elapsed | Bleedout pauses during `4.0s` revive; teammate lives; reviver gets `+150 SP` |
| `SUR-T05` | Bucket C | MPPM 4P: Let 1 player bleed out; clear wave | Dead player spectates, then respawns on `Intermission` with `M9 Tact-9mm` |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 8 — Tactical Combat, 5-Stage Reload, Arsenal & Dismemberment

> *Source Specification:* `02_Game_Design/06_Combat_Weapons_and_Dismemberment.md`

# Tactical Combat, 5-Stage Mechanical Reload, Full Arsenal, OpenFracture Dismemberment & Overclock

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Deep engineering specification for gunfeel, 5-stage interruptible reload (`WeaponRuntimeState`), dual-raycast `0.45 m` swarm grace, 4-tier hitmarkers, complete v1.0 weapon roster (7 core + 6 `S055–S056` + 2 Wonder Weapons), `OpenFracture` Crawler dismemberment (`REQ-CMB-002`), and Tier I–III Overclock / 4 Signal Ammo Mods.

---

## 1. Five-Stage Interruptible Mechanical Reload (`REQ-CMB-001`)

Unlike arcade shooters that reset reload progress to `0%` on sprint or quick-melee, `WeaponRuntimeState` tracks **five discrete mechanical milestones** so tactical movement interruptions preserve completed physical actions:

```mermaid
stateDiagram-v2
    [*] --> Ready: "Can Fire (Mag > 0)"
    Ready --> Stage1_ReserveLocked: "Press R (0% - 24%)"
    Stage1_ReserveLocked --> Stage2_MagOut: "25% (Empty Mag Ejected)"
    Stage2_MagOut --> Stage3_MagIn: "55% (Fresh Mag Seated)"
    Stage3_MagIn --> Stage4_Chambered: "85% (Bolt/Slide Racked)"
    Stage4_Chambered --> Ready: "100% (Ammo Transferred)"

    Stage2_MagOut --> Interrupted_MagOut: "Sprint / Quick-Melee"
    Stage3_MagIn --> Interrupted_MagIn: "Sprint / Quick-Melee"
    Interrupted_MagOut --> Stage2_MagOut: "Resume R (Starts at 25%)"
    Interrupted_MagIn --> Stage3_MagIn: "Resume R (Starts at 55%)"
```

- **Tactical vs. Dry Reload:** If `MagAmmo > 0` when pressing `R` (a bullet remains in the chamber), `Stage4_Chambered` (`85% → 100%`) is skipped, reducing total reload time by `15%`.
- **`QuickHands` Perk (`2000 SP`):** Multiplies all 5 stage durations by **`0.60x`** (`40%` faster).
- **Shell-by-Shell Shotgun (`M870 Pump`):** Loads 1 shell per `0.45 s` (`0.27 s` w/ `QuickHands`); pressing `Fire` immediately interrupts and shoots loaded shells.

---

## 2. Dual-Raycast `0.45 m` Swarm Grace & 4-Tier Hitmarkers (`REQ-CMB-001`)

### 2.1 Dual-Raycast Anti-Clip Ballistics
When zombies press against the player inside `0.45 m`, a muzzle-origin raycast can clip behind a zombie's capsule collider or into a nearby wall. `WeaponRuntimeAdapter` fires:
1. **Primary Eye Ray (`0.0 m → 0.45 m`):** Evaluates solely against `ZombieHitbox` layer (`SwarmGraceDistance = 0.45 m`). If a zombie hitbox is struck within `0.45 m`, the shot registers cleanly even if the viewmodel barrel overlaps geometry.
2. **Standard Ballistic Ray (`0.45 m → WeaponRange`):** Evaluates `Environment + ZombieHitbox` using `Physics.RaycastNonAlloc` (`0 B` GC) with penetration pass-through (`1` extra target for `MK14 Scout` / `Bolt-308` / Overclock T2+).

### 2.2 Four-Tier Hitmarker Matrix
| Tier | Trigger Condition | Crosshair Visual | Audio Cue (`WeaponAudioPresenter`) | Economic Award |
|---|---|---|---|---|
| **1. Body Hit** | Standard torso/limb hit | Crisp White `+` (`0.10 s`) | Dry thud tick | `+10 SP` |
| **2. Armor Deflect** | `ArmoredRiot` vest/helmet (`60%` reduction) | Metallic Grey chevron + spark VFX | High-pitched steel ricochet | `+10 SP` |
| **3. Critical Head / Weakpoint** | Head hitbox or `SignalHusk` back nodule (`3.0x`) | Bright Amber `X` (`0.14 s`) | Crisp bone/glass crunch | `+10 SP` (Kill: `+100 SP`) |
| **4. Kill / Dismember** | Fatal blow or `OpenFracture` limb sever | Bold Crimson `X` (`0.18 s`) | Low-end impact thump + pop | `+60..+500 SP` |

---

## 3. Complete v1.0 Weapon Roster (`BL-CZ-WPN`)

### 3.1 Core Launch Arsenal (`BalanceCatalog.CreateDefaultV2` — `S005–S041`)
| Class | `WeaponId` | Name | Body | Head | RPM | Mag / Res | Reload | Source / Cost | Tactical Niche |
|---|---|---|---:|---:|---:|---:|---:|---|---|
| Pistol | `wpn_m9_9mm` | `M9 Tact-9mm` | `32` | `2.2x` | `400` | `15 / 120` | `1.7s` | Spawn (`D-006`) | Early SP leg-tap & Downed sidearm |
| Revolver | `wpn_357_revolver` | `357 Signal Revolver` | `95` | `2.8x` | `160` | `6 / 60` | `2.4s` | Wall `750 SP` | Early 1-tap head-pops (`W1–W5`) |
| SMG | `wpn_compact_45` | `Compact-45 SMG` | `28` | `1.8x` | `780` | `32 / 256` | `1.9s` | Wall `1250 SP` | High-mobility kiting & SP farming |
| Shotgun | `wpn_m870_pump` | `M870 Pump` | `192` (`8×24`) | `1.6x` | `75` | `8 / 64` | `2.6s` | Wall `1500 SP` | Chokepoint clearing & Crawler leg blasts |
| Carbine | `wpn_ar556_carbine` | `AR-556 Carbine` | `44` | `2.1x` | `640` | `30 / 240` | `2.1s` | Wall `1750 SP` | All-round workhorse for Exfil/Endless |
| DMR | `wpn_mk14_scout` | `MK14 Scout` | `88` | `2.5x` | `280` | `12 / 96` | `2.3s` | Wall `2000 SP` | *Howler* interrupt & *SignalHusk* nodules |
| **Wonder 1** | `wpn_arc_disruptor` | `Arc-Relay Disruptor` | `140` | `2.0x` | `150` | `12 / 72` | `2.5s` | Box (`12%`) / Quest | Chains cyan arc to `4` targets + `1.2s` stun |

### 3.2 Phase `P05` Arsenal Expansion (`S055–S057`)
| Class | `WeaponId` | Name | Body | Head | RPM | Mag / Res | Reload | Source |
|---|---|---|---:|---:|---:|---:|---:|---|
| PDW | `wpn_vector_9pdw` | `Vector-9PDW` | `24` | `1.9x` | `1020` | `36 / 288` | `1.8s` | Supply Box |
| Auto Shotgun | `wpn_auto_12` | `Auto-12 Breacher` | `144` (`8×18`) | `1.5x` | `240` | `12 / 84` | `2.9s` | Supply Box |
| Assault Rifle | `wpn_ak_762` | `AK-762 Heavy` | `58` | `2.2x` | `540` | `30 / 210` | `2.4s` | Wall `1850 SP` / Box |
| Burst Rifle | `wpn_burst_br3` | `Burst-BR3 Tactical` | `46` (3-rd) | `2.3x` | `720` | `30 / 240` | `2.0s` | Wall `1600 SP` / Box |
| Bolt Sniper | `wpn_bolt_308` | `Bolt-308 Precision` | `220` | `3.2x` | `55` | `5 / 50` | `2.8s` | Supply Box |
| LMG | `wpn_lmg_249` | `LMG-249 Suppressor` | `48` | `1.9x` | `700` | `80 / 320` | `4.2s` | Supply Box |
| **Wonder 2** | `wpn_acoustic_pulse` | `Acoustic Pulse Cannon` | `185` | `1.6x` | `90` | `8 / 48` | `2.8s` | Quest / Box (`S057`) |

---

## 4. `OpenFracture` Dismemberment & Deliberate *Crawler* Tactics (`REQ-CMB-002`)

| Hitbox Zone | Damage Multiplier | Dismemberment Threshold | Gameplay Consequence |
|---|---:|---:|---|
| **Head** | Weapon Head Mult (`1.6x–3.2x`) + `+25%` (`HollowPoint`) | Lethal blow to Head | Physical `OpenFracture` Head-Pop + `+40 SP` critical bonus; cancels *Howler* scream. |
| **Torso** | `1.0x` (`0.4x` on `ArmoredRiot` vest) | None (localized wound decal) | Standard kill (`+60–110 SP`). |
| **Left / Right Arm** | `0.85x` | `40%` Total HP | Severs arm; reduces zombie melee reach by `15%`. |
| **Left / Right Leg** | `0.80x` | **`45%` Total HP** | **Severs leg without killing zombie → converts into `0.85 m/s` Crawler!** |
| **SignalHusk Back Nodule** | **`3.0x`** | `30%` Boss HP per nodule (×2) | Staggers Boss for `2.0s` and exposes core. |

- **Pool Caps & Reduced Gore (`REQ-UI-001`, `REQ-PERF-003`):** Hard FIFO pool of **`24` severed limbs** and **`64` blood decals** (`0 B/frame` GC). When **Reduced Gore** is toggled ON, blood bursts and detached limb meshes are suppressed, while leg-break stagger and `0.85 m/s` **Crawler** conversion remain **100% functionally identical**.

---

## 5. Signal Overclock (Tier I–III) & 4 Signal Ammo Mods

| Upgrade | Cost (`SP + Salvage`) | Damage Mult | Mag & Reserve Bonus | Visual / Audio Signature |
|---|---|---:|---:|---|
| **Overclock Tier I** | `2500 SP + 50 Salvage` | `1.75x` | `+25%` | Subtle magenta circuit emissive (`#C044E5`) + punchier layered shot audio |
| **Overclock Tier II** | `5000 SP + 120 Salvage` | `2.50x` | `+50%` | Bright magenta rail glow + `1`-target bullet penetration |
| **Overclock Tier III** | `10000 SP + 250 Salvage` | `3.50x` | `+75%` | Pulsing cyan-magenta overdrive tracer + max audio punch |

| Signal Ammo Mod (`1500 SP + 60 Salvage`) | Proc Chance / Cooldown | Effect | Best Counter Against |
|---|---|---|---|
| **`Incendiary`** | `20%` / `10s` ICD | Ignites target (`4.0s` burn, `35%` weapon dmg/s), spreads to `2` adjacent zombies | Dense `Shambler` / `Runner` trains |
| **`CryoSlow`** | `25%` / `6s` ICD | Chills target (`-45%` move speed for `4.0s`, `+15%` shatter damage) | Fast `Runner` & Blackout `Stalker` |
| **`ArcChain`** | `15%` / `12s` ICD | Jumps electric arc across `3` targets (`1.0s` stun + `85` bonus dmg) | Crowd control & *Howler* interruption |
| **`ArmorShred`** | `30%` / `4s` ICD | Permanently shatters `ArmoredRiot` vest/helmet & deals `+40%` vs `SignalHusk` | `ArmoredRiot` & `SignalHusk` Boss |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public interface ICoopWeaponDriver
    {
        void EquipWeapon(string weaponId, OverclockTier tier, AmmoModType ammoMod, byte savedReloadStage);
        bool TryFire(out ShotTelemetry telemetry);
        void BeginOrResumeReload(bool hasQuickHands);
        void InterruptReloadForAction();
        bool TryQuickMelee(out MeleeTelemetry telemetry);
    }

    public readonly struct ShotTelemetry
    {
        public readonly uint ShotId;
        public readonly UnityEngine.Vector3 Origin;
        public readonly UnityEngine.Vector3 Direction;
        public readonly byte HitTier; // 0:Miss, 1:Body, 2:Armor, 3:Head, 4:Kill/Dismember
        public readonly ushort HitZombieEntityId;
        public readonly byte HitZone; // 0:Torso, 1:Head, 2:LArm, 3:RArm, 4:LLeg, 5:RLeg, 6:BossNodule
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs / CoopWeaponLoadoutDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `WeaponRuntimeAdapter.cs / CoopDismembermentBridge.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `WeaponController / WeaponRuntimeState / MeleeAttackResolver / ZombieDismemberment` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopReloadAndSwarmGracePlayModeTests.cs / CoopDismembermentCrawlerPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Lag-Compensated Hit Validation & Dismemberment Sync (`S023`, `S025`)
1. Client fires locally with zero delay (instant recoil, muzzle flash, casing eject, audio).
2. Client sends `FireCommandPacket(ShotId, Origin, Dir, ClientTick)` to Host.
3. Host rewinds zombie hitboxes inside `LagCompensationBuffer` (`<= 200 ms` clamp) and resolves authoritative HitZone, damage, Ammo Mod proc, and `DismemberMask` bitflip.
4. Host replies with `HitConfirmPacket(ShotId, HitTier, SpDelta)` for exact client hitmarker audio/visuals and embeds the updated `DismemberMask` byte in the `30 Hz` `CoopSnapshotCodec` zombie entry so all 4 clients see the exact same severed limb / Crawler transition.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-CMB-01` | `SwarmGraceDistance` | `0.45 m` | Dual-raycast close-range guarantee |
| `BL-CZ-CMB-02` | `QuickMeleeDamage / Cooldown` | `65 / 0.75 s` | 2-hit kill W1 Shambler (`+130 SP` kill) |
| `BL-CZ-CMB-03` | `LegSeverThresholdRatio` | `0.45` | `45%` of total HP triggers Crawler |
| `BL-CZ-CMB-04` | `CrawlerMoveSpeed` | `0.85 m/s` | Slow enough for tactical wave management |
| `BL-CZ-CMB-05` | `SeveredLimbPoolCap / BloodDecalCap` | `24 / 64` | Hard FIFO zero-alloc caps (`REQ-PERF-003`) |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player interrupts reload at `54%` (just before `Stage3_MagIn`)** | Resumes from `Stage2_MagOut (25%)`; ammo only seats once `55%` milestone is crossed. |
| **Shotgun fires 8 pellets at 150 ms ping** | Single `FireCommandPacket` with deterministic `ShotId` seed reproduces identical 8-pellet spread pattern on Host without sending 8 separate RPCs. |
| **Leg severed on a zombie already at `5%` HP** | If remaining HP `<= 0`, zombie dies cleanly instead of spawning an unkillable `0 HP` Crawler. |
| **Reduced Gore toggled mid-match** | Immediately hides active severed limb meshes and blood pools without altering any active Crawler's AI state or hitbox. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Zero-Alloc VFX (`S012`):** `CosmeticCasingPool`, muzzle flashes, tracer lines, spark bursts (Armor), and `Free Blood VFX` are pre-warmed at scene load (`0 B/frame` GC).
- **Audio (`S011`):** Per-stage mechanical reload Foley (`MagOut`, `MagIn`, `SlideRack`) routed through `WeaponAudioPresenter` & `ProductionAudio` Priority Voice Bus.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `CMB-T01` | Bucket B | PlayMode: Interrupt reload at `60%` with Sprint, then press `R` | Resumes at `Stage3_MagIn (55%)` and completes in remaining `45%` time |
| `CMB-T02` | Bucket B | PlayMode: Stand `0.30 m` from 5 zombies against a wall and fire | `100%` of shots hit zombie capsules (`SwarmGraceDistance = 0.45 m`) |
| `CMB-T03` | Bucket B | PlayMode: Shoot `Shambler` leg for `50%` HP with Reduced Gore OFF & ON | Converts to `0.85 m/s` Crawler in both modes; `0` gore meshes when ON |
| `CMB-T04` | Bucket C | MPPM 4P (`150 ms` RTT): Client head-pops moving `Runner` | Host `LagCompensationBuffer` confirms `HitTier = 4`; all 4 clients see Head-Pop |
| `CMB-T05` | Bucket D | Windows Profiler: 60s continuous full-auto firing + 40 zombies | `0 B/frame` GC alloc; severed limbs `<= 24`; decals `<= 64` |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 9 — Host-Only Zombie AI & Six Infected Archetypes

> *Source Specification:* `02_Game_Design/07_Zombie_AI_and_Archetypes.md`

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


---

# Chapter 10 — Wave Director Mathematics & Pacing

> *Source Specification:* `02_Game_Design/08_Wave_Director_and_Pacing.md`

# Wave Director Mathematics, Scaling Curves, Special Waves & Disconnect Adaptation

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the deterministic Pure C# `WaveDirectorDomain` formulas for zombie counts $N(w, p)$, active caps $C_{\text{active}}(p) \le 40$, piecewise HP curves $H(w)$, Last-Three Sprint acceleration, Blackout & Boss wave composition, and mid-wave client disconnect queue scaling (`REQ-NET-002`).

---

## 1. Deterministic Scaling Formulas (`WaveDirectorDomain.cs` — `BL-CZ-WAVE`)

Every match across Solo (`1P`) and Co-op (`2–4P`) uses exact closed-form formulas in Pure C# (`noEngineReferences: true`):

### 1.1 Total Zombies Per Wave $N(w, p)$
$$N(w, p) = \operatorname{round}\Big(\big(6 + 4w + 0.35 \cdot w^{1.45}\big) \cdot \big(1 + 0.45(p - 1)\big)\Big)$$
Where $w \ge 1$ is the current wave index and $p \in \{1, 2, 3, 4\}$ is the active connected player count at wave start.

### 1.2 Simultaneous Active Zombie Cap $C_{\text{active}}(p)$
$$C_{\text{active}}(p) = \min\big(24 + 4(p - 1), \; 40\big)$$
- `1P`: `24` active · `2P`: `28` active · `3P`: `32` active · `4P`: `36` active · Hard Engine Cap `MaxActiveCap = 40` (reserves `4` slots for Exfil Siege / Boss adds without breaching the `531B` snapshot or `2.5 ms` Host AI CPU budgets).

### 1.3 Piecewise Zombie Base Health Curve $H(w)$
- **Early Linear Ramp (Waves `1–9`):**
  $$H(w) = 100 + 45(w - 1)$$
- **Mid Exponential Ramp (Waves `10–30`):**
  $$H(w) = \operatorname{round}\big(H(w - 1) \times 1.11\big), \quad H(10) = 511$$
- **Late Endless Ramp (Waves `31+`):**
  $$H(w) = \min\Big(\operatorname{round}\big(H(w - 1) \times 1.05\big), \; 5500\Big)$$
  *(Hard HP ceiling of `5500` ensures Overclock Tier III + HollowPoint + Traps remain tactically rewarding past Wave 40 rather than devolving into infinite bullet sponges.)*

---

## 2. Archetype Composition & Special Wave Schedule

| Wave Milestone | Archetype Mix | Special Director Event |
|---|---|---|
| **Waves `1–2`** | `100% Shambler` | Clean onboarding; slow `1.8 m/s` pace. |
| **Waves `3–4`** | `75% Shambler`, `25% Runner` | Vaulting *Runners* break static holding positions. |
| **Wave `5` (and every `5n`)** | **`65% Stalker`, `35% Howler`** | **Blackout Storm Wave:** Floodlights flicker/dim, fog intensifies; clearing grants squad **Max Ammo + `+100 Salvage`**. |
| **Waves `6–9`** | `45% Shambler`, `25% Runner`, `15% Howler`, `15% ArmoredRiot` (`W7+`) | Full tactical target-priority triad. |
| **Wave `10`** | Mixed + **`1× SignalHusk` Boss** | Blackout + First Boss encounter (`100%` `+75 Salvage`). |
| **Wave `15`** | Mixed + **`1× SignalHusk` Boss** | Blackout + **`CanStartExfil = true`** (if Relay Steps 1–2 complete). |
| **Wave `20+`** | Mixed + **`2× SignalHusk` Boss** (every `5n`) | Peak endless pressure; spawns accelerate (`0.45 s` min interval). |

---

## 3. Pacing Modulators & Disconnect Resilience (`REQ-NET-002`)

1. **Spawn Cadence Curve:** Interval between individual spawns tightens from `1.80 s` (Wave 1) down to `0.45 s` (Wave 20+), modulated by active zone count.
2. **Last-Three Acceleration:** When `RemainingTotal <= 3` and `SpawnQueue.Count == 0`, surviving standing `Shamblers` accelerate to `3.6 m/s` so wave endings never drag across a `140 m` arena. **Crucial Exception:** Deliberately severed **Crawlers (`0.85 m/s`)** are **EXEMPT** from Last-Three Sprint so players retain full wave-tail pacing control!
3. **Mid-Wave Client Disconnect Scaling (`REQ-NET-002`):** When a player drops (`p_old → p_new`), `WaveDirectorDomain.OnPlayerDisconnected(p_new)` computes the ratio $r = \frac{1 + 0.45(p_{\text{new}} - 1)}{1 + 0.45(p_{\text{old}} - 1)}$ and trims **pending unspawned** zombies in `SpawnQueue` proportionally (never despawning zombies currently in combat right in front of players). If `SpawnQueue` empties and `AliveCount == 0`, wave completes immediately with zero softlock.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum MatchPhase : byte
    {
        Lobby, Intermission, Spawning, Active,
        BlackoutWave, ExfilSiege, EndlessMode,
        VictoryExfil, SquadWipe
    }

    public sealed class WaveDirectorDomain
    {
        public const int MaxActiveCap = 40;
        public int CurrentWave { get; private set; }
        public MatchPhase Phase { get; private set; }
        public int ActiveCount { get; private set; }
        public int PendingQueueCount { get; private set; }
        public bool CanStartExfil => CurrentWave >= 15;

        public static int ComputeWaveTotalZombies(int wave, int playerCount);
        public static int ComputeActiveCap(int playerCount);
        public static int ComputeBaseZombieHealth(int wave);
        public void BeginNextWave(int activePlayerCount);
        public void RequeueStrandedZombie(ushort entityId, int remainingHp, ZombieArchetype archetype);
        public void OnPlayerDisconnected(int remainingPlayerCount);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopWaveSpawnDirector.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Noise/GameplayNoiseSystem.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `WaveDirectorDomainTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Wave State Replication
- `CurrentWave`, `MatchPhase`, `RemainingTotal` (`ActiveCount + PendingQueueCount`), and `IntermissionSecondsRemaining` replicate via Host-owned `NetworkVariable`s.
- All wave transitions fire a single reliable `WaveTransitionRpc(wave, isBlackout, isExfil)` triggering synchronized HUD banners, lighting state transitions (`CoopLightingController`), and audio stings across all 4 clients.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-WAV-01` | `IntermissionDuration` | `12.0 s` (`5.0 s` W1) | Allows perk/ammo/door spending |
| `BL-CZ-WAV-02` | `SpawnIntervalRange` | `1.80 s → 0.45 s` | Scales linearly W1→W20 |
| `BL-CZ-WAV-03` | `MaxActiveCap` | `40` | Hard CPU/netcode ceiling |
| `BL-CZ-WAV-04` | `HpCeilingWave31Plus` | `5500 HP` | Prevents infinite bullet-sponge scaling |
| `BL-CZ-WAV-05` | `LastThreeSprintThreshold` | `<= 3 remaining` | Exempts deliberate Crawlers |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player disconnects during `Intermission`** | Next wave calculates $N(w, p_{\text{new}})$ cleanly with updated player count. |
| **3 of 4 clients disconnect simultaneously on Wave 12** | `OnPlayerDisconnected` trims `SpawnQueue` to Solo scale; match continues smoothly to wave end without softlock. |
| **Stranded zombie re-queued when `SpawnQueue` is empty** | Re-enters `Active` spawn slot immediately with preserved HP; does not prematurely trigger `Intermission`. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Top-Left:** Minimalist wave numeral (`WAVE 05` in crimson/cyan for Blackout), compact skull counter showing `RemainingTotal`, and subtle `EXFIL AVAILABLE` badge at Wave `15+`.
- **Audio:** Iconic cold-synth round-start horn; deep power-down thrum entering Blackout Wave; dramatic choir/radio sting on `SignalHusk` spawn.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `WAV-T01` | Bucket A | `WaveDirectorDomainTests`: Verify $N(w,p)$, $H(w)$, $C_{\text{active}}(p)$ W1–W40 | Exact match to `14_Balance_Catalog_BL_CZ.md`; cap never `> 40` |
| `WAV-T02` | Bucket A | `WaveDirectorDomainTests`: Drop 4P→1P mid-Wave 10 | Pending queue shrinks proportionally; `RemainingTotal` never negative |
| `WAV-T03` | Bucket B | PlayMode: Leave 1 Crawler + 2 Shamblers at end of Wave 4 | 2 Shamblers sprint (`3.6 m/s`); Crawler stays `0.85 m/s` |
| `WAV-T04` | Bucket C | MPPM 4P: Clear Wave 5 Blackout | All 4 clients receive Max Ammo + `+100 Salvage` + lights restore |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 11 — Arena Map Topology & 3-Map Blueprints

> *Source Specification:* `02_Game_Design/09_Arena_Maps_and_Topology.md`

# Arena Map Topology, Spatial Engineering Laws & 3-Map Production Blueprints

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the mandatory spatial engineering laws (`REQ-MAP-001`) and full 6-zone topological blueprints for all three single-resident arenas: *Ash Creek Relay Station* (`140×140 m`), *Pine Ridge Logging Mill* (`150×150 m`), and *Blackwater Quarantine Clinic* (`130×130 m`), including `1u = 1m` `CoopPolygonThemeCatalog` swap anchors.

---

## 1. Non-Negotiable Spatial Engineering Laws (`REQ-MAP-001`)

Every arena is audited automatically by `CoopMapTopologyAuditEditorTool.cs` (`S039`) before Gate `G3` and `G4`:
1. **Zero Dead Ends:** Every unlockable zone MUST connect to at least **2 independent traversal paths** (or feature a purchasable `1000 SP` shortcut gate) so a squad is never mathematically trapped by a single doorway.
2. **Minimum Corridor & Doorway Width (`>= 4.5 m`):** Guarantees a player can juke past `Shamblers` and `ArmoredRiot` units using the `0.25 s` attack token (`REQ-AI-002`) without collision wedging.
3. **Primary Kiting ("Train") Courtyards (`10–14 m` diameter):** Every map includes at least two distinct `10–14 m` open rings with central sightline-breaking props so 4 players can split into 2+ independent trains on Waves `20+`.
4. **Interactable Density Standard:** `18–24` exterior barricaded windows, `4–6` Zone Doors (`750–2000 SP`), `1` Main Power Generator (`1500 SP`), `6` Field Perk Machines, `1` Overclock Bench, `3–4` Mystery Supply Box relocation anchors, `3` Relay Quest Nodes, `1` Exfil Radio, and `2–3` Powered Arena Traps (`1000 SP`, `18s` active, `45s` cooldown).
5. **`1u = 1m` Zero-Pivot Anchor Rule:** All graybox walls, doors, windows, and station pedestals in `S039–S040` are authored on a `1.0 m` metric grid with bottom-center pivots so `S047–S049` POLYGON prefab swaps preserve baked NavMesh and collider clearances with zero rework.

---

## 2. Map 1 — *Ash Creek Relay Station* (`CZ_Arena_AshCreek` · `140×140 m`)

**Theme:** Abandoned Pacific Northwest mountain communications outpost in wet night fog.
**Signature Trap:** High-Voltage Perimeter Electric Fence (`1000 SP`, `18s`, kills normal zombies on contact, stuns `SignalHusk`).

```mermaid
flowchart LR
    Z0["Zone 0: Start Outpost (4 Windows)<br/>M9 Spawn · 357 Revolver (750 SP)"] -->|"750 SP"| Z1["Zone 1: North Depot & Market<br/>Compact-45 (1250 SP) · VanguardRig"]
    Z0 -->|"750 SP"| Z2["Zone 2: South Gas & Garage<br/>M870 Pump (1500 SP) · QuickHands"]
    Z1 -->|"1250 SP"| Z3["Zone 3: Central Power Courtyard (14m Ring)<br/>Main Generator (1500 SP) · Overclock · HollowPoint"]
    Z2 -->|"1250 SP"| Z3
    Z3 -->|"1500 SP"| Z4["Zone 4: North Relay & Exfil Pad<br/>Exfil Radio · Electric Trap (1000 SP) · DeadEye"]
    Z4 -.->|"1000 SP Shortcut"| Z1
    Z3 -->|"1500 SP"| Z5["Zone 5: Sublevel Signal Bunker<br/>Supply Box Start · FieldMedic · AR-556 / MK14"]
    Z5 -.->|"1000 SP Shortcut"| Z2
```

- **Production Schedule:** `S002` Playable baseline → `S039` Full 6-zone graybox (`G3`) → `S047` Final POLYGON art + Occlusion Culling (`G4`).

---

## 3. Map 2 — *Pine Ridge Logging Mill* (`CZ_Arena_PineRidgeMill` · `150×150 m`)

**Theme:** Floodlit timber-processing mill beside a cold misty river gorge with elevated catwalks and log yards.
**Signature Trap:** Twin-Blade Sawmill Rip-Saw (`1000 SP`, `18s`, high-gore dismemberment lane across main hangar chokepoint).

| Zone | Area & Role | Key Stations & Wall Buys | Connections |
|---|---|---|---|
| **Zone 0** | Entry Gatehouse (`4` windows) | `357 Revolver` (`750 SP`), `Overdrive` (unpowered) | `750 SP` → Zone 1 / Zone 2 |
| **Zone 1** | Drying Hangar (`5` windows) | `Compact-45` (`1250 SP`), **Twin-Blade Sawmill Trap (`1000 SP`)** | `1250 SP` → Zone 3 |
| **Zone 2** | River Log Yard (`14 m` open kiting ring) | `M870 Pump` (`1500 SP`), `VanguardRig`, Supply Box Anchor 1 | `1250 SP` → Zone 3 |
| **Zone 3** | Boiler House & Turbine Yard | **Main Generator (`1500 SP`)**, **Overclock Bench**, `QuickHands` | `1500 SP` → Zone 4 / Zone 5 |
| **Zone 4** | Underground Drainage Tunnel | `AR-556` (`1750 SP`), `FieldMedic`, Shortcut to Zone 1 (`1000 SP`) | Loop back to Zone 1 |
| **Zone 5** | Watchtower Helipad & Relay Dish | **Exfil Radio**, `MK14 Scout` (`2000 SP`), `DeadEye` + `HollowPoint` | Loop back to Zone 2 (`1000 SP`) |

- **Production Schedule:** `S040` Full 6-zone graybox (`G3`) → `S048` Final POLYGON art + Sawmill VFX (`G4`).

---

## 4. Map 3 — *Blackwater Quarantine Clinic* (`CZ_Arena_BlackwaterClinic` · `130×130 m`)

**Theme:** Claustrophobic night-time field hospital, ambulance bay, underground morgue, and rooftop helipad extraction.
**Signature Trap:** Chemical Decontamination Mist Chamber (`1000 SP`, `20s`, heavy AoE slow + armor-shredding corrosive DoT).

| Zone | Area & Role | Key Stations & Wall Buys | Connections |
|---|---|---|---|
| **Zone 0** | Triage Reception (`4` windows) | `357 Revolver` (`750 SP`), `FieldMedic` | `750 SP` → Zone 1 / Zone 2 |
| **Zone 1** | East & West Clinic Wards | `Compact-45` (`1250 SP`), **Decon Mist Trap (`1000 SP`)**, `QuickHands` | `1250 SP` → Zone 3 |
| **Zone 2** | Ambulance Courtyard (`12 m` kiting ring) | `M870 Pump` (`1500 SP`), `VanguardRig`, Supply Box Anchor 1 | `1250 SP` → Zone 3 |
| **Zone 3** | Underground Morgue & Backup Power | **Main Generator (`1500 SP`)**, **Overclock Bench**, `HollowPoint` | `1500 SP` → Zone 4 / Zone 5 |
| **Zone 4** | Field Tent Infirmary (`12 m` secondary ring) | `AR-556` (`1750 SP`), `Overdrive`, Shortcut to Zone 1 (`1000 SP`) | Loop back to Zone 1 |
| **Zone 5** | Rooftop Helipad & Relay Tower | **Exfil Radio**, `MK14 Scout` (`2000 SP`), `DeadEye` | Dual staircase loop to Zone 2 |

- **Production Schedule:** `S049` Graybox-to-Final POLYGON layout + Occlusion Culling (`G4`).

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    [System.Serializable]
    public struct ArenaZoneDefinition
    {
        public int ZoneId;
        public string ZoneNameKey;
        public bool StartsUnlocked;
        public int[] ConnectedZoneIds;
        public UnityEngine.Transform[] ZombieSpawnNodes;
        public CoopBarricadeInteractable[] WindowBarricades;
    }

    public sealed class ArenaTopologyDescriptor : UnityEngine.MonoBehaviour
    {
        public string MapId; // "map_ash_creek", "map_pine_ridge", "map_blackwater"
        public ArenaZoneDefinition[] Zones;
        public UnityEngine.Transform[] SupplyBoxAnchors;
        public UnityEngine.Transform[] RelayNodeAnchors;
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs (ZoneDoorSpecs)` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPolygonThemeCatalog.cs / CoopSpawnNodeSelector.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `Unity NavMeshSurface + Occlusion Culling` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopMapTopologyAuditEditorTool.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Scene Loading & Zone Unlock Synchronization
- All 4 players load the exact same single-resident scene via `NetworkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single)` before `Intermission` begins.
- `UnlockedZonesBitmask` (`uint`, supports up to 32 zones) replicates via `NetworkVariable<uint>`. When Host opens a Zone Door, clients disable the door blocker visual/collider and play the breach animation deterministically.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-MAP-01` | `MinCorridorWidth` | `4.5 m` | Audited automatically (`REQ-MAP-001`) |
| `BL-CZ-MAP-02` | `MinKitingRingDiameter` | `10.0 – 14.0 m` | Supports 2+ simultaneous squad trains |
| `BL-CZ-MAP-03` | `ArenaBoundsExtent` | `<= 160×160 m` | Matches `QuantizedPosition16` (`~4.9 mm` precision) |
| `BL-CZ-MAP-04` | `MaxStaticDrawCalls` | `<= 150 / frame` | Enforced via URP SRP Batcher + Occlusion Culling |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player jumps onto prop trying to break NavMesh** | All non-walkable props use smooth angled top colliders or ceiling clip planes; zombies retain `PathPartial` fallback. |
| **Zone Door opened while player stands inside doorframe** | Door opens outward/upward or disables collider immediately on unlock so players are never pushed out of bounds. |
| **Trap activated while teammate runs through** | Arena traps deal `0` damage to players (`D-005` Friendly Fire OFF) unless Hardcore mutator is active (`20` non-lethal warning shock). |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Zone Entry Toast:** Subtle top-center typography (`CENTRAL POWER COURTYARD`) fades in for `2.5 s` on zone transition, helping squads call out positions cleanly.
- **Acoustic Zones:** Reverb zones distinguish indoor concrete bunkers (`Sublevel`, `Morgue`) from open cold-night courtyards.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `MAP-T01` | Bucket B | Editor Audit: Run `CoopMapTopologyAuditEditorTool` on all 3 scenes | `0` dead-end zones; all corridors `>= 4.5 m`; `100%` NavMesh connectivity |
| `MAP-T02` | Bucket B | PlayMode: Walk perimeter and kite 24 zombies in `Zone 3` ring | Zero snagging on props; zero NavMesh off-link stalls |
| `MAP-T03` | Bucket D | Windows Profiler: Camera sweep across all 6 zones with 4 flashlights | `<= 150` draw calls; `p95 <= 16.67 ms` (`REQ-PERF-001`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 12 — Barricades, Power Grid & Six Field Perks

> *Source Specification:* `02_Game_Design/10_Barricades_Power_and_Perks.md`

# Window Barricades, Facility Power Grid, Six Field Perks & Overclock Bench

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the window fortification economy (`0..6` planks, `+15 SP`, `150 SP/wave` cap), the Facility Power Grid state switch (`1500 SP`), exact mathematical effects of all 6 Field Perks (`REQ-PRK-001`), and the full Overclock Bench crafting matrix.

---

## 1. Window Barricades (`CoopBarricadeInteractable`)

- **Structure:** Every arena features `18–24` exterior zombie entry windows, each holding **`0` to `6` wooden/steel planks** (`MaxBarricadePlanks = 6`).
- **Zombie Breaching:** Zombies outside an active window stop at the exterior slot and rip `1` plank every **`1.80 s`** (`10.8 s` to breach a full `6/6` window). Zombies vault through only when `Planks == 0`.
- **Player Repair (`[F]`):** Holding `F` (`0.95 s/plank`, or `0.57 s` with `QuickHands`) nails `1` plank back into place and awards **`+15 SP`**, strictly capped at **`150 SP` per player per wave** (`REQ-ECO-001`) to prevent infinite 1-zombie wave-1 farming.
- **Carpenter Power-Up:** Instantly restores all arena windows to `6/6` planks and grants `+200 SP` to every living player.

---

## 2. Facility Power Grid (`CoopPowerGeneratorInteractable` — `1500 SP`)

Activating the Main Power Generator in Zone 3 is the defining mid-match turning point of every arena:
1. **Before Power (`powerOnline == false`):** Arena is lit solely by moonlight, emergency amber beacons (`#D99B26`), and player flashlights. All 6 Field Perk Machines, the Overclock Bench, Arena Traps, and Relay Nodes display `[REQUIRES FACILITY POWER]`.
2. **Activation (`1500 SP`, Idempotent Host Command):** Heavy turbine spin-up SFX plays globally; `CoopLightingController` sweeps on cold cyan floodlights (`#38BDF8`) across kiting courtyards; all Perk Machines, Overclock Bench, Traps, and Relay Step 2 unlock simultaneously.

---

## 3. Six Field Perks (`BalanceCatalog.cs` — `REQ-PRK-001`)

Players hold up to **`4` Perks** (`DefaultMaxPerkSlots = 4`) by default, expandable to **`6`** (`ExpandedMaxPerkSlots = 6`) by completing the Secret Easter Egg (`S058`). Duplicate purchases of an owned Perk are blocked.

| # | `PerkType` | Cost (`SP`) | Machine Glow | Exact Mathematical Modifier | Strategic Role |
|---:|---|---:|---|---|---|
| 1 | **`VanguardRig`** | `2500 SP` | Crimson `#EF4444` | `MaxHp: 100 → 175` (`+75%`) | Essential survivability against `Runner` & `SignalHusk` |
| 2 | **`QuickHands`** | `2000 SP` | Emerald `#22C55E` | `ReloadDuration × 0.60`, `SwapDuration × 0.60`, `BarricadeRepair × 0.60` | Massive DPS uptime for `M870`, `LMG-249`, `357` |
| 3 | **`FieldMedic`** | `1500 SP` | Sky Cyan `#38BDF8` | `ReviveDuration: 4.0s → 2.0s`, `HpRegenDelay: 4.5s → 3.0s` | Mandatory Co-op anchor & faster combat recovery |
| 4 | **`Overdrive`** | `2000 SP` | Amber `#F59E0B` | `MoveSpeed × 1.12`, `StaminaRegen × 1.40` | Elite kiting speed (`8.06 m/s` sprint) |
| 5 | **`HollowPoint`** | `2500 SP` | Gold `#EAB308` | `HeadshotMult += 0.25x` (`+25%` crit), `ArmorPenetration +35%` | Melts `ArmoredRiot` & `SignalHusk` nodules |
| 6 | **`DeadEye`** | `1500 SP` | Violet `#A855F7` | `AdsDuration × 0.70`, `HipfireSpread × 0.65`, weakpoint highlight | Precision snap-aiming for DMR/Revolver/Sniper |

---

## 4. Signal Overclock Bench Full Crafting Matrix (`CoopOverclockBenchInteractable`)

Requires `powerOnline == true`:

| Category | Item / Action | `SP` Cost | `Salvage` Cost | Notes |
|---|---|---:|---:|---|
| **Weapon Scaling** | Overclock Tier I (`1.75x` dmg, `+25%` ammo) | `2500` | `50` | Applies to active weapon slot |
| **Weapon Scaling** | Overclock Tier II (`2.50x` dmg, `+50%` ammo) | `5000` | `120` | Requires Tier I; adds `+1` penetration |
| **Weapon Scaling** | Overclock Tier III (`3.50x` dmg, `+75%` ammo) | `10000` | `250` | Requires Tier II; peak Endless scaling |
| **Ammo Mod** | `Incendiary` / `CryoSlow` / `ArcChain` / `ArmorShred` | `1500` | `60` | Replaces any prior Ammo Mod on active weapon |
| **Survivability** | Full Armor Plates (`100 AP`) | `0` | `50` | Refills armor to `100` |
| **Survivability** | Solo Self-Revive Charge (1P Solo only, max `3`) | `0` | `150` | `REQ-VIS-002` |
| **Equipment** | Refill Frag / Molotov (`2x`) | `0` | `50` | Replaces lethal slot |
| **Equipment** | Craft `Noise Decoy` (`2x`) | `0` | `75` | Replaces tactical slot |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum PerkType : byte
    {
        VanguardRig = 0, QuickHands = 1, FieldMedic = 2,
        Overdrive = 3, HollowPoint = 4, DeadEye = 5
    }

    public sealed partial class CoopEconomyEscrow
    {
        public TransactionStatus TryPurchasePerk(CommandId cmdId, int playerSlot, PerkType perk, bool powerOnline);
        public TransactionStatus TryRepairBarricade(CommandId cmdId, int playerSlot, int currentPlanks, out int awardedSp);
        public TransactionStatus TryPurchaseOverclock(CommandId cmdId, int playerSlot, OverclockTier targetTier, bool powerOnline);
        public TransactionStatus TryPurchaseAmmoMod(CommandId cmdId, int playerSlot, AmmoModType mod, bool powerOnline);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow.cs / BalanceCatalog.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopBarricadeInteractable / CoopPowerGeneratorInteractable / CoopPerkMachineInteractable` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Station & Perk State Sync
- `PowerOnline` (`NetworkVariable<bool>`), `BarricadePlanks` (packed byte array per window), and each player's `OwnedPerksBitmask` (`byte` — 6 bits for 6 Perks) replicate automatically to all clients and late-joiners (`D-003`).
- Perk purchase plays a `1.6 s` client-predicted drink/inject viewmodel animation while Host commits the `OwnedPerksBitmask` change.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-PRK-01` | `DefaultMaxPerkSlots / Expanded` | `4 / 6` | Expanded via Secret EE (`S058`) |
| `BL-CZ-PRK-02` | `PowerGeneratorCost` | `1500 SP` | One-time team unlock |
| `BL-CZ-PRK-03` | `MaxBarricadePlanks` | `6` | `0..6` state per window |
| `BL-CZ-PRK-04` | `PerkPrices` | `1500 / 2000 / 2500 SP` | Matches `BalanceCatalog.CreateDefaultV2` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player tries to buy a 5th Perk before unlocking `ExpandedMaxPerkSlots`** | Rejected with `TransactionStatus.PrerequisiteNotMet`; HUD shows `[PERK SLOTS FULL 4/4]`. |
| **Zombie finishes tearing last plank while player starts repairing** | Host serializes events: if zombie already began vault animation, repair waits `0.5 s` until vault clears window plane. |
| **Player buys `VanguardRig` while at `50/100 HP`** | `MaxHp` rises to `175` and current HP increases by `+75` (`125/175`) so purchase feels immediately rewarding. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Bottom-Center:** 4 (or 6) crisp low-poly Perk badges lit in their signature colors (`Crimson`, `Emerald`, `Cyan`, `Amber`, `Gold`, `Violet`). During Downed Perk Decay (`15s+`), the next Perk about to expire flashes urgently.
- **Audio:** Distinct machine jingle per Perk (`1.5 s` diegetic synth riff) + heavy industrial power-on breaker thud.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `PRK-T01` | Bucket A | `CoopEconomyEscrowTests`: Buy 5th Perk at default cap `4` | Rejected; SP unchanged |
| `PRK-T02` | Bucket A | `CoopEconomyEscrowTests`: Buy Perk with `powerOnline == false` | Rejected (`REQ-PRK-001`) |
| `PRK-T03` | Bucket B | PlayMode: Activate Generator (`1500 SP`) | `powerOnline == true`, cyan floodlights ignite, all 6 Perks unlock |
| `PRK-T04` | Bucket C | MPPM 4P: Player buys `QuickHands` & `VanguardRig` | Reload speed `0.60x` and `175 HP` verified on both Host and Client |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 13 — Cold Tactical Night Atmosphere & Lighting

> *Source Specification:* `02_Game_Design/11_Night_Atmosphere_and_Lighting.md`

# Cold Tactical Night Atmosphere, Dynamic Lighting Phases & URP 17.5.0 Shadow Budgets

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the four dynamic lighting states (Power-Off Darkness, Power-On Cyan Floodlights, Blackout Storm Flicker, Exfil Green/Amber Beacon), the Cold Tactical Night hex palette (`REQ-ART-002`), 4-flashlight URP `17.5.0` Forward+ shadow budgets, and cross-quality readability guarantees (`REQ-ENV-001`).

---

## 1. Four Dynamic Lighting & Atmosphere States

Every arena runs in **Cold Tactical Night** — bright daytime or neon arcade lighting is forbidden (`REQ-ART-002`). Lighting responds dynamically to gameplay milestones via `CoopLightingController.cs`:

| State | Trigger | Ambient / Fog | Key Lights Active | Tactical Readability Goal |
|---|---|---|---|---|
| **1. Power-Off Darkness** | Match Start (`powerOnline == false`) | Deep slate `#252B2F`, exponential fog `0.018` | Moon directional (`#38BDF8` tint, `0.35` int), emergency amber beacons (`#D99B26`), **4 Player Flashlights** | Oppressive claustrophobia; flashlights carve clear `24 m` cones through corridors. |
| **2. Power-On Floodlights** | Generator Activated (`1500 SP`) | Lifted cold slate, fog eases to `0.012` | Arena overhead cyan floodlights (`#38BDF8`), Perk emissives, magenta Overclock (`#C044E5`) | Dramatic visual payoff; `10–14 m` kiting rings become crisply legible. |
| **3. Blackout Storm (`W5n`)** | `CurrentWave % 5 == 0` | Dense storm fog (`0.032`), desaturated vignette | Overhead floodlights dim to `15%` with electrical flicker; **`Stalker` cyan eye glints** pop | High-tension flanking ambush; flashlights become vital again. |
| **4. Exfil Siege (`W15+`)** | `MatchPhase.ExfilSiege` | Stormy haze (`0.020`) | Pulsing **Exfil Green (`#2EC770`)** + Amber warning strobe at Exfil Pad | Unmistakable visual beacon guiding all 4 teammates to extraction. |

---

## 2. URP `17.5.0` Forward+ & 4-Flashlight Shadow Budget (`REQ-PERF-001`)

With 4 players shining dynamic spotlights simultaneously alongside 40 zombies, naive shadow settings can destroy GPU frame time. Project: Last Signal leverages **Unity 6 URP `17.5.0` Forward+** rendering:
- **Forward+ Light Culling:** Eliminates the legacy 8-additional-lights-per-object cap cleanly across large courtyards.
- **Shadow Allocation Rules:**
  - **Moon Directional Light:** `1` shadow cascade (`Low/Med`) or `2` cascades (`High/Ultra`), `Max Distance = 55 m`.
  - **Local Player Flashlight:** Real-time Spot Light (`Range = 28 m`, `SpotAngle = 52°`, `Soft Shadows = 512px` atlas slice).
  - **Remote Teammate Flashlights (`3×`):** Real-time Spot Lights (`Range = 24 m`) with **Shadow Casting OFF on Low/Med** and **256px Hard Shadows on High/Ultra**, paired with a lightweight volumetric cone mesh so teammates' aim directions remain clearly readable from across the courtyard.
  - **Station & Floodlights:** Baked Lightmaps + Light Probes for static geometry; runtime emission color/intensity swap via `MaterialPropertyBlock` (`0` material instancing overhead).

---

## 3. Cross-Quality Readability Invariant (`REQ-ENV-001`)

Lowering graphics settings (`Ultra → High → Medium → Low`) may scale shadow resolution, bloom quality, and rain/ash particle density, **NEVER**:
- Flashlight range (`28 m` local) or brightness falloff.
- Zombie silhouette rim readability or *Howler*/*Stalker*/*SignalHusk* emissive weakpoint visibility at `15–30 m`.
- Emergency amber Wall Buy / Zone Door / Exfil beacon legibility.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum ArenaLightingState : byte
    {
        PowerOffNight,
        PowerOnFloodlights,
        BlackoutStorm,
        ExfilSiege
    }

    public sealed class CoopLightingController : UnityEngine.MonoBehaviour
    {
        public void SetLightingState(ArenaLightingState targetState, float transitionSeconds = 1.25f);
        public void SetPlayerFlashlightEnabled(int playerSlot, bool enabled);
        public void ApplyQualityPreset(int qualityLevel); // Enforces REQ-ENV-001 invariant
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `WaveDirectorDomain.MatchPhase` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopLightingController.cs / CoopPolygonThemeCatalog.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Rendering/RenderPipelineAdapter.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `UrpLightingParityAuditTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Lighting & Flashlight Replication
- `ArenaLightingState` derives deterministically from replicated `PowerOnline` + `WaveDirectorDomain.MatchPhase` — zero extra bandwidth needed.
- Player Flashlight toggle (`L`) packs into `CoopSnapshotCodec` player `flags` byte (`Bit3:FlashlightOn`) so teammates immediately see each other's beams turn on/off.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-ENV-01` | `LocalFlashlightRange / Angle` | `28 m / 52°` | Constant across all quality presets (`REQ-ENV-001`) |
| `BL-CZ-ENV-02` | `FogDensity (Off / On / Blackout)` | `0.018 / 0.012 / 0.032` | Linear/Exp2 URP Volume override |
| `BL-CZ-ENV-03` | `ShadowMaxDistance` | `55 m` | Keeps URP shadow pass under `1.5 ms` |
| `BL-CZ-ENV-04` | `VolumeUpdateMode` | `Via Scripting` | Avoids per-frame URP Volume stack polling |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Power turned ON during a Wave 5 Blackout** | Generator activates (`powerOnline = true`), perks unlock immediately, floodlights flicker at Blackout `15%` until Blackout ends, then surge to `100%`. |
| **4 players shine flashlights on same wall** | URP ACES Tonemapping clamps specular blowout; zero white-screen blinding. |
| **Player toggles Flashlight off to save FPS** | Toggle is purely atmospheric/tactical; zero frame-rate penalty when all 4 flashlights are ON. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Atmospheric Audio:** Cold wind & distant generator hum (Power-Off) → steady electrical transformer buzz (Power-On) → heavy rain/thunder cracks (Blackout).
- **Post-Processing:** URP Volume with subtle ACES Tonemapping, restrained Bloom (threshold `1.15` so only cyan/amber/magenta emissives glow), and `0` aggressive chromatic aberration or motion blur by default.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `ENV-T01` | Bucket A | `urp_verification_audit.json` check | `0` shader errors, `0.0` pink pixel ratio, `URP 17.5.0` locked |
| `ENV-T02` | Bucket B | PlayMode: Transition `PowerOff → PowerOn → Blackout → Exfil` | Fog, floodlights, and emissives blend smoothly without GC spikes |
| `ENV-T03` | Bucket D | Windows Low vs. High visual comparison at `25 m` | All 6 zombie silhouettes and weakpoints clearly readable on Low (`REQ-ENV-001`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 14 — Guided Relay Quest, Wave 15+ Exfil & Secret Easter Egg

> *Source Specification:* `02_Game_Design/12_Relay_Quest_Exfil_and_EasterEgg.md`

# Two-Tier Quest Architecture: Guided Relay Quest, Wave 15+ Exfil Siege & Secret Easter Egg

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies Layer A (the 100% solo-completable 3-Step Guided Relay Quest leading to Wave 15+ `90s` Exfil Siege or Endless Mode in `S031–S032`) and Layer B (the unguided Secret Hardcore Easter Egg in `S058` unlocking `ExpandedMaxPerkSlots = 6` and permanent `MetaProfileStore` badges).

---

## 1. Layer A — Guided Tactical Main Quest (`S031–S032` · `REQ-VIS-002`)

Every arena features a clean, HUD-guided 3-step objective chain completable in **1P Solo** or **2–4P Co-op** without ever requiring simultaneous multi-player switches:

```mermaid
flowchart LR
    S1["Step 1: Restore Facility Power<br/>(Open Zone Doors -> Activate Generator 1500 SP)"] --> S2["Step 2: Align 3 Signal Relay Nodes<br/>(Defend each node 20s -> +500 SP & +25 Salvage/node)"]
    S2 --> S3{"Step 3: Reach Wave 15+<br/>Interact with Exfil Radio"}
    S3 -->|"Vote Exfil"| Exfil["90s Exfil Siege<br/>(Clear Zone + SignalHusk -> VictoryExfil)"]
    S3 -->|"Continue"| Endless["Endless Mode<br/>(Wave 16+ High-Round Records & Secret EE)"]
```

### 1.1 Relay Node Defense Rules (`Step 2`)
- **Activation:** Any player interacts (`E`) with one of the 3 powered Relay Nodes located in distinct outer zones.
- **Defense Ring (`8.0 m` radius):** Progress fills from `0% → 100%` over **`20.0 s`** while at least 1 living player stands inside the ring (`+15%` fill rate per additional teammate inside).
- **Solo Fairness (`REQ-VIS-002`):** Stepping outside the ring briefly to kite a `Runner` or dodge a `SignalHusk` **pauses** progress rather than resetting it (`0%` decay for `8.0 s`, gentle `-3%/s` decay thereafter).
- **Reward:** Each locked node broadcasts a cyan sky-beam, plays a radio confirmation, and awards **`+500 SP` + `+25 Salvage`** to the entire squad.

### 1.2 Wave `15+` Exfil Siege (`Step 3` — `S032`)
- **Trigger:** Once all 3 Relay Nodes are aligned AND `CurrentWave >= 15`, `CoopExfilRadioInteractable` activates with a pulsing `#2EC770` beacon.
- **Squad Vote (`2–4P`):** Initiating Exfil opens a non-blocking `15 s` vote banner (`F1/Y` Accept, `F2/N` Decline). Majority wins (`1P` starts immediately).
- **`90 s` Extraction Siege:**
  - Countdown starts at `90.0 s`; Exfil pad perimeter illuminates green.
  - Accelerated mixed horde spawns + `1× SignalHusk` Boss (at `60 s` remaining).
  - Victory triggers when `Timer == 0` AND all remaining zombies inside the Exfil pad (`15 m`) are eliminated (with a `15 s` overtime grace to finish stragglers).
  - **Victory Bonus:** `+50%` Account XP multiplier + `Fastest Exfil` Map Record commit to `MetaProfileStore`.

---

## 2. Layer B — Secret Hardcore Easter Egg (`S058`)

Designed for veteran *CoD Zombies* puzzle hunters with **zero HUD waypoint guidance**:
1. **Clue Discovery:** After Power On, 3 hidden shortwave radios emit distinct Morse/frequency tones matching color-coded junction boxes across the arena.
2. **Ammo Mod Resonance Puzzle:** Players must shoot the 3 junction boxes in ascending frequency order using matching **Signal Ammo Mods** (`CryoSlow`, `ArcChain`, `Incendiary`) — 100% doable solo by swapping mods at the Overclock Bench (`REQ-VIS-002`).
3. **Signal Husk Overload Encounter:** Solving the sequence triggers an optional lockdown wave against an empowered **Overloaded Signal Husk** with 3 shield phases.
4. **Permanent & Match Rewards:**
   - **In-Match:** Unlocks **`ExpandedMaxPerkSlots = 6`** immediately for all squad members + drops a free **Wonder Weapon** (`Arc-Relay Disruptor` or `Acoustic Pulse Cannon`).
   - **Meta (`MetaProfileStore`):** Permanently unlocks the arena's **Master Signal Badge** and exclusive cosmetic weapon camo.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum RelayQuestStage : byte
    {
        AwaitPower = 0,
        AlignNodes = 1,      // 0..3 nodes aligned
        AwaitWave15 = 2,
        ExfilUnlocked = 3,
        ExfilInProgress = 4,
        ExfilCompleted = 5
    }

    public sealed class CoopRelayQuestDomain
    {
        public RelayQuestStage Stage { get; private set; }
        public byte AlignedNodesBitmask { get; private set; } // Bits 0..2
        public float ExfilRemainingSeconds { get; private set; }
        public bool SecretEasterEggCompleted { get; private set; }

        public void OnPowerActivated();
        public bool TryCompleteRelayNode(int nodeIndex);
        public bool CanTriggerExfil(int currentWave);
        public void TickExfilTimer(float deltaSeconds, int remainingExfilZombies);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopRelayQuestDomain.cs / WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopRelayQuestController.cs / CoopExfilSiegeController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopRelayAndExfilSoloPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Quest & Vote Replication
- `RelayQuestStage`, `AlignedNodesBitmask`, active node `DefenseProgress01`, and `ExfilRemainingSeconds` replicate via Host `NetworkVariable`s so late-joiners and reconnecting HUDs always match Host truth.
- Exfil vote tallies run strictly on Host (`SubmitExfilVoteServerRpc(bool accept)`).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-QST-01` | `RelayNodeCount / DefenseTime` | `3 nodes / 20.0 s` | `8.0 m` ring; `+15%`/extra player |
| `BL-CZ-QST-02` | `RelayNodeReward` | `+500 SP / +25 Salvage` | Squad-wide per node |
| `BL-CZ-QST-03` | `ExfilMinWave / SiegeDuration` | `Wave 15 / 90.0 s` | Plus `15 s` straggler clear grace |
| `BL-CZ-QST-04` | `ExfilXpMultiplier` | `1.50x` | Rewarded in `MetaProfileStore` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player fails `90 s` Exfil timer (`15 s` overtime expires with zombies alive)** | Exfil chopper/signal aborts cleanly; squad is NOT wiped — match shifts to `EndlessMode` and Exfil Radio re-arms at Wave `20`. |
| **Only 1 player alive during Exfil Siege** | Victory still triggers if the lone survivor clears the pad; dead spectators share Victory XP. |
| **Exfil Vote tied (`1` Yes, `1` No in 2P, or `2` vs `2` in 4P)** | Tie defaults to **Continue Endless** (`60 s` cooldown before re-voting) so players aren't forced out of a high-round run. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Top-Left:** Concise 1-line objective tracker (`[OBJECTIVE] Align Signal Relays (1/3)`), hidden automatically during Secret EE steps.
- **VFX:** Each aligned Relay fires a crisp `#38BDF8` beam toward the central dish; Exfil Pad deploys pulsing `#2EC770` perimeter flares.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `QST-T01` | Bucket A | `CoopRelayQuestDomainTests`: Trigger Exfil at Wave `14` vs `15` | Blocked at W14; allowed at W15 after 3 nodes aligned |
| `QST-T02` | Bucket B | PlayMode (1P Solo): Complete Power → 3 Nodes → Wave 15 Exfil | `VictoryExfil` reached solo (`REQ-VIS-002`); `1.5x` XP saved |
| `QST-T03` | Bucket C | MPPM 4P: Vote `3 Yes / 1 No` on Exfil Radio | `90s` Exfil Siege starts synced across all 4 clients |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 15 — Co-op UI/UX, Ping Wheel, Steam Lobby & Accessibility

> *Source Specification:* `02_Game_Design/13_UI_HUD_Lobby_and_Accessibility.md`

# Co-op UI/UX Architecture, Minimalist HUD, 6-Way Ping Wheel, Steam Lobby & Accessibility

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the production UGUI/TextMeshPro HUD layout, zero-allocation string update discipline, mandatory 6-way Tactical Ping Wheel (`D-008`), Steam P2P Lobby & Checksum handshake UI (`REQ-DAT-002`), and full accessibility suite (`Reduced Gore`, colorblind hitmarkers, directional subtitles, rebinding — `REQ-UI-001`).

---

## 1. Minimalist Co-op HUD Spatial Map (`S034`)

Designed for zero screen clutter in dark night arenas while communicating all critical survival state at a glance:

| Screen Anchor | HUD Elements | Update Cadence / Alloc Rule |
|---|---|---|
| **Top-Left** | Wave Numeral (Normal / Blackout / Exfil), Remaining Zombie count, 1-line Relay Objective | Event-driven (`0 B/frame` dirty-flag) |
| **Bottom-Left** | Own HP bar + 2-segment Armor bar + Bleed `[H]` alert; stacked **3 Teammate Cards** (Name, HP, SP, Downed `45s` ring) | Event-driven + `10 Hz` bar lerp |
| **Bottom-Center** | Active **Field Perks (`4–6`)** + Active **Power-Up Timers** (`2x SP`, `Insta`, `Power Surge`) | Radial fill `Image.fillAmount` |
| **Bottom-Right** | **`SP`** & **`Salvage`** counters (with `+SP` floating delta toasts), Active Weapon + Overclock badge + Ammo Mod icon + `Mag / Reserve` + 5-Stage Reload bar, Secondary slot silhouette, Frag/Decoy counts | Dirty-flag cached `StringBuilder` |
| **Center** | Dynamic spread Crosshair, 4-Tier Hitmarker, Contextual Interact Prompt (`[E] ...`), `4.0s` Revive radial ring | Per-frame alpha/scale only |
| **Overlay (`Tab`)** | 4-Player Scoreboard: Kills, Headshots, Revives, Downs, SP, Ping (`ms`), Mute toggle | Active only while `Tab` held |

---

## 2. Six-Way Tactical Ping Wheel (`D-008` — `S035`)

Ensures effortless 4P coordination without requiring microphones:
- **Quick Tap (`Middle Click`):** Context-smart ping — looking at a Zone Door pings `Open Door (750 SP)`, looking at a `SignalHusk` pings `Boss Spotted`, looking at terrain pings `Move Here`.
- **Hold (`Middle Click`, `> 0.18 s`):** Opens 6-slice radial wheel:
  1. **Revive / Need Help** (Crimson cross)
  2. **Group Up / Kite Here** (Cyan chevron)
  3. **Power / Relay Objective** (Amber lightning)
  4. **Need Ammo / Overclock** (Magenta mag)
  5. **High-Value Threat (Howler/Boss)** (Orange warning)
  6. **Exfil / Move to Pad** (Emerald beacon)
- **Spam Guard:** Max `3` active pings per player (`2.0 s` cooldown after `3` rapid pings); each ping lasts `8.0 s` with world-space screen-edge clamping + localized radio callout.

---

## 3. Main Menu, Steam P2P Lobby & Checksum Handshake Flow (`S036–S037`)

```mermaid
flowchart LR
    Title["Main Menu<br/>(Play Solo · Co-op Lobby · Armory · Settings · Quit)"] --> Solo["Solo Setup<br/>(Map Select -> Instant LocalLoopback)"]
    Title --> Coop["Co-op Lobby<br/>(Host Steam Lobby · Join Invite · Room Code)"]
    Coop --> Handshake{"BalanceCatalog.ComputeChecksum()<br/>SHA-256 Match?"}
    Handshake -->|Match| Ready["Lobby Ready Room<br/>(1-4P · Map Vote · Armory · Hardcore Mutator)"]
    Handshake -->|Mismatch| Reject["Clear Error Modal:<br/>Version/Balance Mismatch"]
    Ready --> Match["Load Single-Resident Arena Scene"]
```

---

## 4. Accessibility Compliance Suite (`REQ-UI-001` — `S038`, `S051`)

| Accessibility Feature | Options | Gameplay Parity Guarantee |
|---|---|---|
| **Reduced Gore** | `OFF` (Default) / `ON` | Suppresses blood bursts, decals, and detached limb meshes; **100% preserves** `0.85 m/s` Crawler conversion and hitmarkers. |
| **Colorblind Hitmarker & Beacon Palettes** | `Default`, `Protanopia`, `Deuteranopia`, `Tritanopia` | Remaps Critical/Kill hitmarkers, Perk icons, and Ping colors to high-contrast safe hues. |
| **Directional Threat Subtitles** | `OFF` / `ON` (Configurable size `80%–140%`) | Renders `[HOWLER SCREAM -> RIGHT]`, `[BLACKOUT STARTING]`, `[TEAMMATE DOWNED]` with directional arrows. |
| **Reduced Camera Shake** | `OFF` / `ON` | Scales flinch/explosion/boss shockwave camera shake to `20%`. |
| **UI Scale & Input Rebinding** | HUD Scale `0.80x – 1.25x`; Full KBM Rebinding + Toggle/Hold Sprint/ADS/Crouch | Persisted atomically in local settings JSON. |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum TacticalPingType : byte
    {
        NeedHelp = 0, GroupUp = 1, PowerOrRelay = 2,
        NeedAmmo = 3, HighThreat = 4, ExfilBeacon = 5
    }

    public readonly struct TacticalPingPacket
    {
        public readonly byte SenderSlot;
        public readonly TacticalPingType PingType;
        public readonly QuantizedPosition16 WorldPos;
        public readonly ushort TargetEntityId; // 0 if terrain
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.ComputeChecksum() / MetaProfileStore.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopZombiesHud.cs / CoopPingWheelController.cs / CoopLobbyUiController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Input/UiFocus + kenney_input-prompts_1.5` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopHudZeroAllocPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### UI & Ping Replication
- `TacticalPingPacket` (`10 bytes`) transmits via reliable RPC to Host → broadcast to all clients (rate-limited on Host to `3` pings per `4.0 s`).
- Lobby readiness, selected map ID, and `BalanceCatalog.ComputeChecksum()` exchange via Steam Lobby Metadata + NGO `ConnectionApprovalCallback` (`REQ-DAT-002`).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-UI-01` | `PingLifetime / RateLimit` | `8.0 s / 3 per 4s` | Prevents visual/audio spam |
| `BL-CZ-UI-02` | `HudScaleRange` | `0.80x – 1.25x` | Supports 1080p, 1440p, 4K & Steam Deck |
| `BL-CZ-UI-03` | `HudGcAllocBudget` | `0 B / frame` | Pre-cached strings & `TMP_Text.SetCharArray` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Client joins lobby with modified `BalanceCatalog`** | `ConnectionApprovalCallback` rejects join with localized modal `"Build version or balance checksum mismatch."` |
| **Player opens `Esc` Pause in 1P Solo vs 4P Co-op** | 1P Solo freezes `Time.timeScale = 0` (`REQ-VIS-001`); 4P Co-op unlocks cursor and overlays menu while match continues live. |
| **Ultra-wide `21:9` or `16:10` monitor** | Canvas Scaler uses `Scale With Screen Size (1920×1080, Match 0.5)` with safe-area padding so HUD elements never clip. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Typography:** Clean geometric tactical sans-serif (`TMP` SDF with full Turkish + English diacritics: `Ğ, ğ, Ş, ş, İ, ı, Ö, ö, Ü, ü, Ç, ç` verified in `S059`).
- **Input Glyphs:** Powered by `Assets/ThirdParty/UI/kenney_input-prompts_1.5/` with automatic KBM ↔ Xbox/PlayStation glyph swap.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `UI-T01` | Bucket B | PlayMode: 60s active HUD updates (SP, ammo, timers) | `0 B/frame` GC allocations from `CoopZombiesHud` |
| `UI-T02` | Bucket C | MPPM 4P: Send Ping Wheel callouts + check `Tab` scoreboard | All 4 clients see exact world markers and live ping `ms` |
| `UI-T03` | Bucket C | MPPM Negative Test: Alter 1 byte of client `BalanceCatalog` | Connection rejected cleanly with checksum mismatch modal (`REQ-DAT-002`) |
| `UI-T04` | Bucket D | Windows QA: Test `1920×1080`, `2560×1440`, `3440×1440`, TR/EN | Zero overlapping text, zero missing Turkish glyphs |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---


---

# Chapter 16 — Master Balance Catalog, Netcode & 72-Sprint Production Plan

> *Source Specification:* `02_Game_Design/14_Balance_Catalog_BL_CZ.md`

# Master Balance Catalog (`BL-CZ-*`), Wave Tables, Weapon TTK & Economy Verification

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** The single authoritative numerical ledger (`ADR-010`) synchronized 1:1 with `BalanceCatalog.CreateDefaultV2()` and SHA-256 verified via `BalanceCatalog.ComputeChecksum()`. Includes complete Wave 1–30 scaling, 6-archetype combat stats, 7+6+2 weapon TTK analysis, and full SP/Salvage economy tables.

---

## 1. Wave Scaling Master Table (`BL-CZ-WAVE` — Waves `1–30`)

| Wave | Base HP $H(w)$ | 1P Total | 2P Total | 3P Total | 4P Total | Active Cap | Spawn Interval | Special Event |
|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `1` | `100` | `10` | `15` | `19` | `24` | `24..36` | `1.80 s` | `Shambler` only |
| `2` | `145` | `15` | `22` | `28` | `35` | `24..36` | `1.73 s` | `Shambler` only |
| `3` | `190` | `20` | `29` | `37` | `46` | `24..36` | `1.66 s` | **`Runner` enters** |
| `4` | `235` | `25` | `36` | `47` | `58` | `24..36` | `1.59 s` | Fast `Shambler` mix |
| `5` | `280` | `30` | `43` | `57` | `70` | `24..36` | `1.52 s` | **BLACKOUT (`Stalker` + `Howler` → Max Ammo + `100 Salv`)** |
| `7` | `370` | `40` | `58` | `76` | `94` | `24..36` | `1.37 s` | **`ArmoredRiot` enters** |
| `9` | `460` | `50` | `73` | `96` | `118` | `24..36` | `1.23 s` | Peak linear ramp |
| `10` | `511` | `56` | `81` | `106` | `131` | `24..36` | `1.16 s` | **BLACKOUT + `1× SignalHusk` Boss** |
| `12` | `629` | `66` | `96` | `126` | `156` | `24..36` | `1.02 s` | Mid-game Overclock T1/T2 check |
| `15` | `860` | `82` | `119` | `156` | `194` | `24..36` | `0.80 s` | **BLACKOUT + `1× SignalHusk` + EXFIL UNLOCKED** |
| `20` | `1450` | `113` | `164` | `215` | `265` | `24..36` | `0.45 s` | **BLACKOUT + `2× SignalHusk` Boss** |
| `25` | `2443` | `149` | `216` | `283` | `350` | `24..36` | `0.45 s` | Peak Overclock T2/T3 transition |
| `30` | `4120` | `189` | `274` | `360` | `445` | `24..36` | `0.45 s` | Endless ceiling approach (Cap `5500 HP` at W36+) |

---

## 2. Zombie Archetype Combat Ledger (`BL-CZ-AI`)

| `ZombieArchetype` | First Wave | HP Mult | W10 HP | W15 HP | Speed (`m/s`) | Damage | Bleed | Kill `SP` | Salvage Chance & Amount |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `Shambler` | `1` | `1.00x` | `511` | `860` | `1.8` | `25` | `0%` | `+60` | `20% (+10)` |
| `Runner` | `3` | `0.75x` | `383` | `645` | `5.8` | `20` | `15%` | `+70` | `25% (+10)` |
| `Howler` | `5` | `1.10x` | `562` | `946` | `3.2` | `25` | `5%` | `+90` | `35% (+15)` |
| `ArmoredRiot` | `7` | `1.80x` | `920` | `1548` | `2.6` | `35` | `10%` | `+110` | `50% (+20)` |
| `Stalker` | `5n` | `0.85x` | `434` | `731` | `6.1` | `30` | `20%` | `+80` | `25% (+10)` + Wave `+100` |
| `SignalHusk` | `10` | `8.50x` | `4344` | `7310` | `3.5 / 7.0` | `55` | `25%` | `+500` | `100% (+75)` |

---

## 3. Core Weapon TTK & Shots-to-Kill (Headshot) Verification (`BL-CZ-WPN`)

Verifies `REQ-VIS-003` (Wall Buys + Overclock cleanly carry Wave 15 Exfil and Wave 25+ Endless):

| Weapon | Base Head Dmg | Tier I (`1.75x`) | Tier II (`2.50x`) | Tier III (`3.50x`) | W15 Headshots (T2) | W25 Headshots (T3) |
|---|---:|---:|---:|---:|---:|---:|
| `M9 Tact-9mm` (`32 × 2.2`) | `70.4` | `123.2` | `176.0` | `246.4` | `5` | `10` |
| `357 Revolver` (`95 × 2.8`) | `266.0` | `465.5` | `665.0` | `931.0` | `2` | `3` |
| `Compact-45` (`28 × 1.8`) | `50.4` | `88.2` | `126.0` | `176.4` | `7` | `14` |
| `M870 Pump` (`192 × 1.6`) | `307.2` | `537.6` | `768.0` | `1075.2` | `2` | `3` |
| `AR-556 Carbine` (`44 × 2.1`) | `92.4` | `161.7` | `231.0` | `323.4` | `4` | `8` |
| `MK14 Scout` (`88 × 2.5`) | `220.0` | `385.0` | `550.0` | `770.0` | `2` | `4` |
| `Arc-Relay Disruptor` (`140 × 2.0`) | `280.0` | `490.0` | `700.0` | `980.0` | `1–2` (+4 chain) | `3` (+4 chain) |

*(Adding `HollowPoint` `+0.25x` reduces W15–W25 headshots-to-kill by a further `10%–14%`.)*

---

## 4. Complete Economy Price Ledger (`BL-CZ-ECO`)

| Category | Item | `SP` Cost | `Salvage` Cost | Notes |
|---|---|---:|---:|---|
| **Start** | Match Starting Balance | `+500 SP` | `0` | Per player |
| **Doors** | Zone Doors (Tier 1 → Tier 5) | `750 / 1000 / 1250 / 1500 / 2000` | `0` | Team-shared unlock |
| **Power** | Main Power Generator | `1500` | `0` | Unlocks Perks, Overclock, Traps, Relay |
| **Box** | Mystery Supply Drop Box | `950` | `0` | `12%` Wonder Weapon weight |
| **Traps** | Electric Fence / Sawmill / Decon Mist | `1000` | `0` | `18–20s` active, `45s` cooldown |
| **Perks** | `FieldMedic` / `DeadEye` | `1500` | `0` | Powered required |
| **Perks** | `QuickHands` / `Overdrive` | `2000` | `0` | Powered required |
| **Perks** | `VanguardRig` / `HollowPoint` | `2500` | `0` | Powered required |
| **Overclock** | Tier I / Tier II / Tier III | `2500 / 5000 / 10000` | `50 / 120 / 250` | `1.75x / 2.50x / 3.50x` |
| **Ammo Mod** | `Incendiary` / `CryoSlow` / `ArcChain` / `ArmorShred` | `1500` | `60` | Powered required |
| **Tactical** | Armor (`100 AP`) / Lethal / `Noise Decoy` / Solo Self-Revive | `0` | `50 / 50 / 75 / 150` | Overclock Bench |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public sealed class BalanceCatalog
    {
        public string SchemaVersion { get; } = "3.0.0";
        public static BalanceCatalog CreateDefaultV2();
        public string ComputeChecksum(); // Deterministic canonical SHA-256 hex (64 chars)
        public float GetOverclockDamageMultiplier(OverclockTier tier); // 1.0, 1.75, 2.50, 3.50
        public float GetOverclockAmmoMultiplier(OverclockTier tier);   // 1.0, 1.25, 1.50, 1.75
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs / WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopZombieMatchController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `WeaponDefinition / ZombieDefinition` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `WaveDirectorDomainTests.cs / CoopWeaponLoadoutTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### SHA-256 Lobby Handshake (`REQ-DAT-002`)
- `BalanceCatalog.ComputeChecksum()` serializes every weapon, archetype, perk, overclock, and wave constant in canonical invariant-culture order (`CultureInfo.InvariantCulture`) and hashes with SHA-256.
- Any single-digit mismatch between Host and Client rejects connection at the lobby gate before gameplay begins.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-CAT-01` | `ChecksumAlgorithm` | `SHA-256 (InvariantCulture)` | Locale-independent across TR/EN OS |
| `BL-CZ-CAT-02` | `PlaytestTuningGates` | `S041 (G3)` & `S063 (G5)` | Empirical adjustments logged in `06_Implementation_Records` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Turkish OS Locale (`tr-TR`) Decimal Separator (`,` vs `.`)** | `ComputeChecksum()` MUST format all floats with `CultureInfo.InvariantCulture` so Turkish Windows players and English Windows players compute identical SHA-256 hashes! |
| **Balance hotfix shipped in `S071 (v1.0.1)`** | Increments catalog checksum; clients on `v1.0.0` receive clear `"Update required"` message on lobby join. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Developer Overlay (Debug Build Only):** `F9` toggles live DPS, active zombie count, `BalanceCatalog` checksum prefix (`8` hex chars), and wave economy telemetry during `S041` and `S062` balance playtests.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `BAL-T01` | Bucket A | Run `ComputeChecksum()` under `tr-TR` and `en-US` `CurrentCulture` | Identical 64-char SHA-256 hash (`0` locale drift) |
| `BAL-T02` | Bucket A | Automated DPS Curve Audit (`S041`) | Every Wall Buy at Overclock T2 kills W15 `Shambler` in `<= 2.0 s` |
| `BAL-T03` | Bucket C | MPPM Lobby Join: `tr-TR` client joins `en-US` host | Handshake passes cleanly (`REQ-DAT-002`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---
