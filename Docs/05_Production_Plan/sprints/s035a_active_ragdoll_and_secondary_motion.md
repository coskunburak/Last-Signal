---
doc_id: LS-PLAN-S035A
sprint_id: S035A
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Gameplay Engineering Track III — Priority #1: Physical Combat Feel)
days: D085-D086
status: PLANNED
paid_assets: "0 (Hairibar.Ragdoll + JigglePhysics Open-Source MIT $0)"
target_gate: G3
traceability: [REQ-COMBAT-004, REQ-ANIM-002, REQ-PERF-001, ADR-002, ADR-008, ADR-012]
---

# `S035A` — Active Partial Ragdoll Hit Reactions & Jobs-Based Secondary Motion

> **Phase:** P03 — Gameplay Engineering Track III (1 of 5, Priority #1) · **Timeline:** `D085–D086 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** `https://github.com/hairibar/Hairibar.Ragdoll.git` (Active/Partial Ragdoll) + `https://github.com/naelstrof/JigglePhysics.git` (Unity Jobs Secondary Motion)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Elevate *Last Signal*'s gunplay hit-confirmation to *Left 4 Dead 2 / Killing Floor* tactile quality at `$0` cost: integrate **`Hairibar.Ragdoll`** on top of `S032C` (`CoopZombieAgent` locational hit zones) so non-lethal shotgun/rifle hits physically jolt only the struck upper-body/limb bones via partial active ragdoll and recover smoothly into sprint without breaking NavMesh navigation, while lethal hits hand off cleanly to full ragdoll with directional momentum; pair with **`JigglePhysics`** (Unity Jobs) for zero-overhead secondary motion on 1P weapon charms/slings and zombie cloth/chains.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Baked-Only Hit Reactions:** Keyframed micro-stagger clips (`S032C`) look repetitive when 20+ zombies are shot from varying angles and calibers; partial physics-blended ragdoll creates unique, directional recoil on every single bullet impact.
2. **Ragdoll Explosion & Budget Risk:** Uncapped active ragdolls across 24 simultaneous zombies would spike PhysX CPU time above `16.67 ms` and risk joint instability if hard joint limits are used.
3. **Static Silhouette Accessories:** 1P viewmodel weapon charms/slings and zombie coats/chains stay rigid during sprint, slide (`S032E`), and recoil (`S032D`).

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-004` (Combat Feedback), `REQ-ANIM-002` (Locational Reactions), `REQ-PERF-001` (`0 B/frame` GC, `p95 <= 16.67 ms`) |
| **Governing ADRs** | `ADR-008` (Modular Decomposition — `CoopZombieAgent` net growth `<= +15 LOC`), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Cosmetic physics reaction driven locally from authoritative damage/hit-zone events (`+0 B/s` network delta) |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |

## 2. Entry Criteria & Dependencies
- [ ] `Hairibar.Ragdoll` and `JigglePhysics` installed in `Packages/manifest.json` (inspect resolved `package.json` & `Runtime/*.asmdef` inside `Library/PackageCache/` before modifying `.asmdef` files).
- [ ] Dedicated physics layer `ZombieRagdoll` configured with collision matrix ignoring `NavMesh` / player movement capsules.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`, `cz-s002-verify.py` -> `PASS_S002_STATIC_AUDIT`, `.NET 9` tests `100% PASS`.
- [ ] Feature branch: `feat/s035a-active-ragdoll-jiggle`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `ActiveRagdollReactionDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add exact `Hairibar.Ragdoll` & `JigglePhysics` runtime `.asmdef` names | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopActiveRagdollBudgetManager.cs` (New), `CoopZombieActiveRagdollBridge.cs` (New), `CoopWeaponSecondaryMotionBinder.cs` (New), `CoopZombieAgent.cs` (`<= +15 LOC` hit/death hook) | Create / Extend | Max `8` concurrent active ragdolls; soft joint limits (`limitSpring > 0`); `0 B/frame` steady-state GC |
| **Verification (`Tests`)** | `S035A_Active_Ragdoll_DomainTests.cs`, `S035A_Active_Ragdoll_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Domain Contract
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum RagdollHitZone : byte { Head = 0, Chest = 1, LeftArm = 2, RightArm = 3, Legs = 4 }
    public enum RagdollCaliberClass : byte { PistolSmg = 0, Rifle = 1, Shotgun = 2, Explosive = 3 }

    public readonly struct RagdollImpulseCommand
    {
        public readonly bool Accepted;
        public readonly RagdollHitZone Zone;
        public readonly float ImpulseNewtonSeconds;
        public readonly float BlendAlpha;       // 0..1 partial ragdoll blend weight
        public readonly float RecoverySeconds;  // time to blend back to keyframed animation
        public readonly bool FullRagdollLethal;

        public RagdollImpulseCommand(bool accepted, RagdollHitZone zone, float impulse, float blendAlpha, float recoverySeconds, bool fullLethal)
        {
            Accepted = accepted;
            Zone = zone;
            ImpulseNewtonSeconds = impulse;
            BlendAlpha = blendAlpha;
            RecoverySeconds = recoverySeconds;
            FullRagdollLethal = fullLethal;
        }
    }

    public sealed class ActiveRagdollReactionDomain
    {
        public const int MaxConcurrentActiveRagdolls = 8;
        public const float MaxImpulseClamp = 42f;
        public const float MinHitIntervalPerAgent = 0.08f;

        public RagdollImpulseCommand EvaluateHit(
            RagdollHitZone zone,
            RagdollCaliberClass caliber,
            bool isLethal,
            int currentActiveRagdollCount,
            float timeSinceLastAgentHit,
            float distanceToPlayerMeters)
        {
            // WP-01: Enforce concurrency cap (<= 8, unless lethal within 18m steals oldest slot),
            // per-agent 0.08s throttle, caliber/zone impulse scaling, and hard MaxImpulseClamp (42 N*s).
            return default;
        }
    }
}
```

## 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` Pure C# `ActiveRagdollReactionDomain`:** Implement deterministic impulse scaling (`PistolSmg: 9`, `Rifle: 16`, `Shotgun: 30`, `Explosive: 42`), partial blend alpha (`0.45–0.85`), recovery window (`0.22s–0.45s`), `MaxConcurrentActiveRagdolls = 8` budget, `0.08s` per-agent hit throttle, and `<= 28m` distance LOD cutoff.
- **`WP-02` UPM Package & `.asmdef` Wiring:** Install `Hairibar.Ragdoll` and `JigglePhysics` via UPM Git URL, inspect exact `Runtime/*.asmdef` names in `Library/PackageCache/`, wire ONLY into `LastSignal.CoopZombies.Runtime.asmdef`, and verify `ZombieRagdoll` physics layer isolation.
- **`WP-03` `CoopActiveRagdollBudgetManager`:** Zero-GC ring-buffer pool tracking up to `8` active ragdoll zombie instances (auto-retires oldest/farthest partial ragdoll when a close lethal kill arrives; puts settled lethal ragdolls to sleep after `3.5s` to reclaim PhysX CPU).
- **`WP-04` `CoopZombieActiveRagdollBridge` + `CoopZombieAgent` Hook:** Attach `Hairibar.Ragdoll` partial animation-matching bridge to zombie prefab/agent (`limitSpring > 0` soft joint limits to prevent joint explosions); apply directional hit impulse to struck bone without interrupting `NavMeshAgent`; hand off to full ragdoll on lethal kill.
- **`WP-05` `CoopWeaponSecondaryMotionBinder` (`JigglePhysics`):** Bind Jobs-based `JigglePhysics` rig profiles onto 1P weapon charm/sling bone slots and zombie coat/chain accessory transforms (strictly excluding primary aiming/muzzle bones), driven cleanly in `LateUpdate` with `0 B/frame` GC.
- **`WP-06` Verification Suite:** `.NET 9` + Unity EditMode `S035A_Active_Ragdoll_DomainTests.cs` and Unity PlayMode `S035A_Active_Ragdoll_PlayModeTests.cs` verifying concurrency cap `<= 8`, impulse clamp `<= 42`, lethal handoff, sleep-reclaim timer, and `0 B/frame` steady-state GC.

## 5. Performance & Safety Budgets
| Budget Dimension | Hard Ceiling | Enforcement |
|---|---|---|
| **Steady-State GC** | **`0 B / frame`** | Fixed-size `CoopZombieActiveRagdollBridge[8]` pool; zero `new` lists or LINQ. |
| **PhysX Active Ragdoll CPU** | **`<= 0.8 ms / frame`** | Hard cap `8` active ragdolls + `28m` LOD cutoff + `3.5s` lethal sleep timer. |
| **Joint Stability** | **Zero ragdoll explosions** | Soft joint limits (`limitSpring > 0`) + clamped max impulse (`42 N*s`). |
| **JigglePhysics CPU** | **`<= 0.15 ms / frame`** | Unity Jobs System batched solve; excluded from main sight/muzzle transforms. |

## 6. Verification Plan (Bucket A & Bucket B)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- **Bucket B:** Run Unity EditMode `S035A_Active_Ragdoll_DomainTests` and PlayMode `S035A_Active_Ragdoll_PlayModeTests`.
- **Manual Feel QA (`CZ_Arena_AshCreek`):** Fire shotgun/rifle into zombie left/right shoulder while sprinting; confirm directional upper-body snap-back without stopping locomotion, clean full ragdoll on kill, and smooth weapon charm sway.
