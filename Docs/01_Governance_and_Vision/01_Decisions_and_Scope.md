---
doc_id: LS-DOC-01
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: CONFIRMED
implementation_status: S001_COMPLETED / S002_IN_PROGRESS_OWNER_UNITY_SIGNOFF
traceability: [ADR-001, ADR-002, ADR-003, ADR-004, ADR-005, ADR-006, ADR-007, ADR-008, ADR-009, ADR-010, ADR-011, ADR-012, D-001, D-002, D-003, D-004, D-005, D-006, D-007, D-008, REQ-GOV-001, REQ-GOV-002, REQ-GOV-003]
---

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

## Deep Engineering Implementation Appendix (`01_Decisions_and_Scope`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/01_Decisions_and_Scope.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `01_Decisions_and_Scope` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `01_Decisions_and_Scope` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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
