---
doc_id: LS-PLAN-S035B
sprint_id: S035B
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Gameplay Engineering Track III — Priority #2: Zero-GC State & Animation Control)
days: D087-D088
status: PLANNED
paid_assets: "0 (Inspiaaa/UnityHFSM + EricHu33/uPlayableAnimation Open-Source MIT $0)"
target_gate: G3
traceability: [REQ-COMBAT-002, REQ-AI-003, REQ-PERF-001, ADR-002, ADR-008, ADR-012]
---

# `S035B` — Zero-GC Hierarchical Combat & Boss State Machines + Playable Animation Layer

> **Phase:** P03 — Gameplay Engineering Track III (2 of 5, Priority #2) · **Timeline:** `D087–D088 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** `https://github.com/Inspiaaa/UnityHFSM.git` (Zero-GC Hierarchical FSM) + `https://github.com/EricHu33/uPlayableAnimation.git` (Playables API Upper-Body Layering)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Eliminate fragile boolean-flag state bugs in *Last Signal*'s weapon handling and boss encounters at `$0` cost: adopt **`UnityHFSM`** for deterministic, `0 B/frame` GC hierarchical state machines governing 1P weapon lifecycle (`Ready -> Firing -> Reloading -> SprintCancel -> MeleeBash -> Equip`) and boss phase state graphs (`Chase -> BarricadeBreach -> TelegraphedRoar -> Enrage -> MicroStagger -> Downed`), paired with **`uPlayableAnimation`** (Unity Playables API) to drive crisp code-controlled AvatarMask crossfades without AnimatorController spiderweb spaghetti.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Boolean Soup in Combat Transitions:** Managing `_isReloading && !_isSprinting && !_isMeleeing && !_isEquipping` across input buffering (`S032B`) invites edge-case state locks (e.g., stuck reload after sprint-cancel or melee bash).
2. **AnimatorController Transition Bloat:** Adding new weapons (P04) or boss attack clips forces manual arrow-wiring in Mecanim graphs; Playables API lets code trigger exact clips with deterministic crossfade durations and AvatarMasks.
3. **GC Safety Requirement:** Naive C# state machines allocate closures or `IEnumerator` coroutines on every transition; `UnityHFSM` executes state logic and transitions with **0 B/frame GC** once initialized.

## 2. Entry Criteria & Dependencies
- [ ] `UnityHFSM` (OpenUPM or Git URL) and `uPlayableAnimation` (`https://github.com/EricHu33/uPlayableAnimation.git`) installed in `Packages/manifest.json`.
- [ ] Exact resolved runtime `.asmdef` references added ONLY to `LastSignal.CoopZombies.Runtime.asmdef` (NEVER to `Domain.asmdef`).
- [ ] Bucket A static audits + `.NET 9` tests `100% PASS`.
- [ ] Feature branch: `feat/s035b-unityhfsm-playables`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `CombatStateGraphDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `UnityHFSM` + `uPlayableAnimation` runtime `.asmdef` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopWeaponStateMachineDriver.cs` (New), `CoopBossPhaseStateMachine.cs` (New), `CoopPlayableUpperBodyMixer.cs` (New), `CoopWeaponViewModelRig.cs` (`<= +15 LOC` hook) | Create / Extend | Zero lambda closure captures in hot `Update()` transitions; `0 B/frame` GC |
| **Verification (`Tests`)** | `S035B_Combat_HFSM_DomainTests.cs`, `S035B_Combat_HFSM_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Domain Contract
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum WeaponCycleState : byte { Equip = 0, Ready = 1, Firing = 2, Reloading = 3, MeleeBash = 4, SprintLowered = 5 }
    public enum BossPhaseState : byte { Stalk = 0, BreachBarricade = 1, TelegraphRoar = 2, EnragedRush = 3, MicroStagger = 4, Dead = 5 }

    public readonly struct WeaponTransitionContext
    {
        public readonly bool FireBuffered;
        public readonly bool ReloadBuffered;
        public readonly bool MeleeBuffered;
        public readonly bool IsSprinting;
        public readonly int AmmoInMag;
        public readonly int ReserveAmmo;
        public readonly float StateElapsedSeconds;
        public readonly float ReloadDurationSeconds;

        public WeaponTransitionContext(bool fire, bool reload, bool melee, bool sprinting, int ammo, int reserve, float elapsed, float reloadDur)
        {
            FireBuffered = fire;
            ReloadBuffered = reload;
            MeleeBuffered = melee;
            IsSprinting = sprinting;
            AmmoInMag = ammo;
            ReserveAmmo = reserve;
            StateElapsedSeconds = elapsed;
            ReloadDurationSeconds = reloadDur;
        }
    }

    public sealed class CombatStateGraphDomain
    {
        public const float ReloadCancelGraceSeconds = 0.08f;

        public static bool CanSprintCancelReload(in WeaponTransitionContext ctx) =>
            ctx.IsSprinting && ctx.AmmoInMag > 0 && ctx.StateElapsedSeconds >= ReloadCancelGraceSeconds;

        public static bool CanFireCancelReload(in WeaponTransitionContext ctx) =>
            ctx.FireBuffered && ctx.AmmoInMag > 0 && ctx.StateElapsedSeconds >= ReloadCancelGraceSeconds;

        public static BossPhaseState EvaluateBossPhase(float hpRatio01, bool inBarricadeRange, bool staggered, bool roarCooldownReady)
        {
            // WP-01: Deterministic priority: Dead -> MicroStagger -> EnragedRush (hp <= 0.40) -> TelegraphRoar -> BreachBarricade -> Stalk
            return default;
        }
    }
}
```

## 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` Pure C# `CombatStateGraphDomain`:** Implement deterministic weapon cancel/priority rules (`CanSprintCancelReload`, `CanFireCancelReload`, `CanMeleeInterrupt`) and boss phase resolution (`Dead > MicroStagger > EnragedRush <= 40% HP > TelegraphRoar > BreachBarricade > Stalk`).
- **`WP-02` Package & `.asmdef` Wiring:** Install `UnityHFSM` and `uPlayableAnimation`, inspect exact `.asmdef` names in `Library/PackageCache/`, wire into `LastSignal.CoopZombies.Runtime.asmdef`.
- **`WP-03` `CoopWeaponStateMachineDriver` (`UnityHFSM`):** Build a hierarchical `StateMachine<WeaponCycleState>` with nested `Combat` sub-FSM (`Ready`, `Firing`, `Reloading`, `MeleeBash`) and `Traversal` (`SprintLowered`, `Equip`), delegating transition guards to `CombatStateGraphDomain` using pre-cached delegates (`0 B/frame` GC).
- **`WP-04` `CoopBossPhaseStateMachine` (`UnityHFSM`):** Build hierarchical boss FSM for *Signal Husk* / *Howler* with clean `OnEnter`/`OnLogic`/`OnExit` hooks firing existing `S034A` impulse roars and `S034D` flashlight voltage surges.
- **`WP-05` `CoopPlayableUpperBodyMixer` (`uPlayableAnimation`):** Wrap `uPlayableAnimation` to crossfade upper-body AvatarMask clips (reload, melee bash, zombie swipe, roar) cleanly at runtime without adding AnimatorController transition arrows; cleanly destroy playable graph in `OnDestroy()`.
- **`WP-06` Verification Suite:** `.NET 9` + EditMode `S035B_Combat_HFSM_DomainTests.cs` and PlayMode `S035B_Combat_HFSM_PlayModeTests.cs` verifying reload-cancel priority, zero state-lock under rapid input spam, boss enrage transition at `<= 40%` HP, PlayableGraph cleanup, and `0 B/frame` GC.

## 5. Performance & Safety Budgets
| Budget Dimension | Hard Ceiling | Enforcement |
|---|---|---|
| **Steady-State GC** | **`0 B / frame`** | All `UnityHFSM` states/transitions constructed once in `Awake()`; zero per-frame lambdas. |
| **CPU Overhead** | **`<= 0.05 ms / frame`** | Flat enum-indexed state machine; zero reflection. |
| **PlayableGraph Hygiene** | **Zero leaked graphs** | Explicit `Destroy()` in `OnDestroy()` verified by PlayMode test. |

## 6. Verification Plan (Bucket A & Bucket B)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- **Bucket B:** Run Unity EditMode `S035B_Combat_HFSM_DomainTests` and PlayMode `S035B_Combat_HFSM_PlayModeTests`.
