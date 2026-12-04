---
doc_id: LS-DOC-05
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: BASELINE_V4
implementation_status: NEW_INPUT_SYSTEM_ACTIVE_S002 / CSP_S022 / PING_S035
traceability: [REQ-INP-001, REQ-VIS-001, REQ-UI-001, ADR-002, ADR-004]
target_sprints: [S002, S005, S008, S022, S035]
---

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

## Deep Engineering Implementation Appendix (`01_Input_and_Kiting_Movement`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/01_Input_and_Kiting_Movement.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `01_Input_and_Kiting_Movement` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `01_Input_and_Kiting_Movement` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `01_Input_and_Kiting_Movement` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `01_Input_and_Kiting_Movement`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `01_Input_and_Kiting_Movement`:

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
