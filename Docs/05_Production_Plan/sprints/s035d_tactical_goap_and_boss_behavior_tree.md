---
doc_id: LS-PLAN-S035D
sprint_id: S035D
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Gameplay Engineering Track III — Priority #4: Tactical Special-Infected AI)
days: D091-D092
status: PLANNED
paid_assets: "0 (crashkonijn/GOAP + ashblue/fluid-behavior-tree Open-Source MIT $0)"
target_gate: G3
traceability: [REQ-AI-001, REQ-AI-003, REQ-PERF-001, ADR-008, ADR-012]
---

# `S035D` — Multi-Threaded Tactical Special-Infected AI (`GOAP` + `Fluid Behavior Tree`)

> **Phase:** P03 — Gameplay Engineering Track III (4 of 5, Priority #4) · **Timeline:** `D091–D092 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** `https://github.com/crashkonijn/GOAP.git?path=/Package#3.1.2` (Multi-Threaded Unity Jobs GOAP) + `https://github.com/ashblue/fluid-behavior-tree.git` (Code-Driven Boss Behavior Tree)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Give *Last Signal*'s special infected and bosses genuine **tactical horror intelligence** without taxing the main thread: keep standard horde shamblers/sprinters on ultra-cheap direct NavMesh pursuit, while upgrading special-infected archetypes (`Stalker`, `Howler`, `Breacher`) with **`crashkonijn/GOAP`** (multi-threaded Unity Jobs planner) so they dynamically choose between flanking behind cover, breaching the weakest barricade, or maintaining sonic-scream range, and driving **`Signal Husk`** boss combo sequences with **`Fluid Behavior Tree`**.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Single-Track Zombie Behavior:** Every enemy running straight down the shortest NavMesh line makes kiting (`S032E`) overly predictable after Round 5.
2. **Main-Thread AI Spike Risk:** Running complex planners on all 30 horde zombies simultaneously would blow the CPU budget; strictly scoping GOAP to **`<= 6` special infected** on staggered `0.25s` replan ticks via Unity Jobs keeps main-thread cost under `0.35 ms`.

## 2. Entry Criteria & Dependencies
- [ ] `crashkonijn/GOAP` (`https://github.com/crashkonijn/GOAP.git?path=/Package#3.1.2`) and `ashblue/fluid-behavior-tree` (`https://github.com/ashblue/fluid-behavior-tree.git`) installed in `Packages/manifest.json`.
- [ ] Exact runtime `.asmdef` references added ONLY to `LastSignal.CoopZombies.Runtime.asmdef`.
- [ ] Bucket A static audits + `.NET 9` tests `100% PASS`.
- [ ] Feature branch: `feat/s035d-tactical-goap-bt-ai`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `SpecialInfectedTacticsDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `GOAP` + `Fluid Behavior Tree` `.asmdef` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopSpecialInfectedGoapBrain.cs` (New), `CoopGoapWorldSensors.cs` (New), `CoopBossBehaviorTreeDriver.cs` (New), `CoopZombieAgent.cs` (`<= +15 LOC` optional brain delegation) | Create / Extend | Max `6` concurrent GOAP planners; `0.25s` replan interval; `0 B/frame` steady-state GC |
| **Verification (`Tests`)** | `S035D_Tactical_AI_DomainTests.cs`, `S035D_Tactical_AI_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Domain Contract
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum SpecialInfectedArchetype : byte { Stalker = 0, Howler = 1, Breacher = 2, SignalHuskBoss = 3 }
    public enum TacticalGoalKind : byte { DirectChase = 0, FlankPlayer = 1, BreachWeakestBarricade = 2, MaintainScreamRange = 3, RepositionCover = 4 }

    public readonly struct TacticalSituationSnapshot
    {
        public readonly SpecialInfectedArchetype Archetype;
        public readonly float DistanceToPlayerMeters;
        public readonly bool PlayerAimingAtSelf;
        public readonly bool HasWeakBarricadeNearby;
        public readonly float HealthRatio01;
        public readonly bool AbilityOffCooldown;

        public TacticalSituationSnapshot(SpecialInfectedArchetype archetype, float dist, bool aimedAt, bool weakBarricade, float hp01, bool abilityReady)
        {
            Archetype = archetype;
            DistanceToPlayerMeters = dist;
            PlayerAimingAtSelf = aimedAt;
            HasWeakBarricadeNearby = weakBarricade;
            HealthRatio01 = hp01;
            AbilityOffCooldown = abilityReady;
        }
    }

    public sealed class SpecialInfectedTacticsDomain
    {
        public const int MaxConcurrentGoapAgents = 6;
        public const float MinReplanIntervalSeconds = 0.25f;

        public static TacticalGoalKind SelectHighestPriorityGoal(in TacticalSituationSnapshot snap)
        {
            // WP-01: Deterministic utility/priority selection per archetype:
            // - Stalker: RepositionCover if PlayerAimingAtSelf && dist > 6m, else FlankPlayer
            // - Howler: MaintainScreamRange (10-18m) if AbilityOffCooldown, else RepositionCover
            // - Breacher: BreachWeakestBarricade if HasWeakBarricadeNearby, else DirectChase
            return default;
        }
    }
}
```

## 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` Pure C# `SpecialInfectedTacticsDomain`:** Implement deterministic tactical goal selection per archetype (`Stalker`, `Howler`, `Breacher`, `SignalHuskBoss`), flank-angle offset calculation (`±65°`), and `0.25s` replan throttle + `<= 6` concurrency cap.
- **`WP-02` Package & `.asmdef` Wiring:** Install `crashkonijn/GOAP` and `ashblue/fluid-behavior-tree`, inspect resolved `.asmdef` names in `Library/PackageCache/`, wire into `LastSignal.CoopZombies.Runtime.asmdef`.
- **`WP-03` `CoopGoapWorldSensors` & `CoopSpecialInfectedGoapBrain`:** Define lightweight GOAP Goals (`FlankGoal`, `BreachBarricadeGoal`, `ScreamRangeGoal`, `EliminatePlayerGoal`), Actions (`MoveToFlankAction`, `BreachBarricadeAction`, `EmitHowlAction`, `MeleeRushAction`), and zero-GC world sensors (`PlayerLineOfSightSensor`, `WeakBarricadeSensor`) running on `0.25s` staggered ticks.
- **`WP-04` `CoopBossBehaviorTreeDriver` (`Fluid Behavior Tree`):** Build the `Signal Husk` boss attack selector tree (`Selector -> [EnragedSlamSequence, TelegraphedRoarSequence, BarricadeSmashSequence, HeavyChaseAction]`) with live Editor Tree Visualizer support.
- **`WP-05` `CoopZombieAgent` Minimal Delegation Hook:** Add a null-safe optional `ITacticalAiBrain` hook (`<= +15 LOC`) so standard horde zombies incur **0** GOAP/BT overhead while special infected seamlessly plug in.
- **`WP-06` Verification Suite:** `.NET 9` + EditMode `S035D_Tactical_AI_DomainTests.cs` and PlayMode `S035D_Tactical_AI_PlayModeTests.cs` verifying archetype goal selection, `<= 6` planner cap, boss BT tick execution, and `0 B/frame` steady-state GC.

## 5. Performance & Safety Budgets
| Budget Dimension | Hard Ceiling | Enforcement |
|---|---|---|
| **Concurrent GOAP Planners** | **`<= 6` special agents** | Overflow specials gracefully fall back to cheap direct pursuit. |
| **AI Main-Thread CPU** | **`<= 0.35 ms / frame`** | Unity Jobs planning + `0.25s` staggered replan interval. |
| **Steady-State GC** | **`0 B / frame`** | Pre-built BT & GOAP configs; zero per-tick sensor allocations. |

## 6. Verification Plan (Bucket A & Bucket B)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- **Bucket B:** Run Unity EditMode `S035D_Tactical_AI_DomainTests` and PlayMode `S035D_Tactical_AI_PlayModeTests`.
