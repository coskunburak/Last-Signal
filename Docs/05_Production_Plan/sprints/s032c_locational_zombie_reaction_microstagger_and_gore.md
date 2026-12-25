---
doc_id: LS-PLAN-S032C
sprint_id: S032C
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D069-D070
status: PLANNED
paid_assets: "0 (Existing Zombie Rigs + OpenFracture + Sonniss Gore Audio + PrimeTween $0)"
target_gate: G3
traceability: [REQ-COMBAT-005, REQ-GORE-001, REQ-PERF-001, ADR-008, ADR-012]
---

# `S032C` — Locational Zombie Reaction, Micro-Stagger & Physical Gore

> **Phase:** P03 — Black Ops Game-Feel Track (3 of 6) · **Timeline:** `D069–D070 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Existing `KevinIglesias` & `AnimationLibraries` Zombie Rigs · `OpenFracture` (installed) · Sonniss GDC Flesh/Gore Audio · PrimeTween UPM
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Transform zombies from "damage-sponge boxes that instantly vanish on 0 HP" into reactive, physical *Black Ops Zombies* bodies: every bullet delivers a **directional skeletal hit-flinch** based on `HitZoneKind` (left shoulder twists torso right, leg shot stumbles or converts to Crawler, lethal headshot triggers instant head pop + crimson spray), applies a **`0.10 s` stopping-power micro-stagger** that slows lunging zombies, and replaces `Destroy(gameObject)` on death with a **pooled directional death-collapse / ragdoll-impulse + 1.5 s corpse linger** before sinking/recycling cleanly.

### 1.2 Root-Cause Diagnosis in Current Codebase
Direct inspection of `CoopZombieAgent.cs` (2,287 LOC), `CoopSeveredLimbPool.cs`, and `CoopVfxPoolManager.cs` exposed four severe combat-feel deficits:
1. **Instant Death Pop-Out (`CoopZombieAgent.cs:1727`):** Lethal hits call `Destroy(gameObject)` on the exact death frame (`0 ms` vanish) instead of letting the player watch the zombie fold, fly backward from a shotgun blast, or collapse cleanly.
2. **Flash-Only Hit Reaction (`CoopZombieAgent.cs:1603`):** Non-lethal hits only trigger `_hitFlashTimer = 0.09f` with zero procedural bone twist/flinch, making bullets feel weightless.
3. **No Stopping-Power Micro-Stagger:** Zombies keep sliding forward at full NavMesh speed while eating rifle rounds, depriving the player of the classic *Black Ops* corner-escape stopping power.
4. **Under-Juiced Head-Pop & Leg-Sever Feedback:** `CoopDismembermentState` and `CoopSeveredLimbPool` already exist in the project (`HitZoneKind.Head`, `LeftArm`, `RightArm`, `LeftLeg`, `RightLeg`), but visual head-pop scale-zeroing + arterial fountain + `Reduced Gore` parity need tight physical synchronization.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-005` (Locational Impact & Stopping Power), `REQ-GORE-001` (Dismemberment + Reduced Gore Parity), `REQ-PERF-001` (`<= 2.50 ms` Host AI CPU) |
| **Governing ADRs** | `ADR-008` (Do NOT bloat `CoopZombieAgent.cs` — extract `CoopZombieHitReactionPresenter.cs`), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Host computes authoritative `MicroStagger` speed scalar & `DismemberMask`; visual bone-flinch & death collapse run locally on all clients |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032B` (Input Buffering & Cancel) · Next: `S032D` (ViewModel Snap Weight, Casings & Muzzle Smoke) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032B Verified"] --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032C: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S032D: ViewModel Snap Weight & Casings"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Verify existing `Zombie Death.fbx`, `Zombie Dying.fbx`, `Zombie Crawl.fbx` under `Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/` and `KevinIglesias/Zombie Animations/` remain untouched (read-only vendor assets).
- [ ] Dedicated feature branch `feat/s032c-locational-zombie-reaction-gore`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `ZombieHitReactionDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopZombieHitReactionPresenter.cs` (New), `CoopZombieDeathCorpsePool.cs` (New), `CoopZombieAgent.cs` (Minimal delegate hook), `CoopSeveredLimbPool.cs` (Impulse tuning), `CoopVfxPoolManager.cs` (Head-pop fountain & arterial spray) | Create / Extend | Keep `CoopZombieAgent.cs` net growth `<= +35 LOC`; `0 B/frame` GC; `MaterialPropertyBlock` only |
| **Verification (`Tests`)** | `S032C_Locational_Reaction_DomainTests.cs`, `S032C_Locational_Reaction_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public readonly struct ZombieHitReactionPlan
    {
        public readonly float SpinePitchDegrees;   // Positive = snap backward, Negative = hunch forward
        public readonly float SpineYawDegrees;     // LeftArm hit -> +Yaw (twist right), RightArm -> -Yaw
        public readonly float HeadSnapPitchDegrees;// Head hit -> sharp -28° snap back
        public readonly float FlinchDurationSeconds;// 0.14s - 0.22s elastic recovery
        public readonly float MicroStaggerSeconds; // 0.10s speed slow (0.0s if immune/cooldown)
        public readonly float MicroStaggerSpeedMul;// 0.35f (65% slow) for standard, 0.70f for Boss/Brute
        public readonly bool TriggerHeadPop;       // Lethal Head hit (or InstaDismember)
        public readonly bool TriggerLegStumble;    // Leg hit above stagger threshold

        public ZombieHitReactionPlan(
            float spinePitchDegrees,
            float spineYawDegrees,
            float headSnapPitchDegrees,
            float flinchDurationSeconds,
            float microStaggerSeconds,
            float microStaggerSpeedMul,
            bool triggerHeadPop,
            bool triggerLegStumble)
        {
            SpinePitchDegrees = spinePitchDegrees;
            SpineYawDegrees = spineYawDegrees;
            HeadSnapPitchDegrees = headSnapPitchDegrees;
            FlinchDurationSeconds = flinchDurationSeconds;
            MicroStaggerSeconds = microStaggerSeconds;
            MicroStaggerSpeedMul = microStaggerSpeedMul;
            TriggerHeadPop = triggerHeadPop;
            TriggerLegStumble = triggerLegStumble;
        }
    }

    /// <summary>
    /// Computes locational bone-flinch impulses and anti-stunlock micro-stagger cooldowns.
    /// </summary>
    public sealed class ZombieHitReactionDomain
    {
        public const float StandardMicroStaggerSeconds = 0.10f;
        public const float MicroStaggerCooldownSeconds = 0.35f; // Prevents infinite SMG stunlock
        public const float StandardSpeedMultiplier = 0.35f;
        public const float HeavyEnemySpeedMultiplier = 0.70f;

        private float _lastMicroStaggerEndTime = -10f;

        public ZombieHitReactionPlan ComputeReaction(
            HitZoneKind hitZone,
            float damageRatioOfMaxHp,
            bool isLethal,
            bool isHeavyOrBoss,
            float simTime)
        {
            // WP-01: Map HitZoneKind -> directional Spine/Head Euler offsets + micro-stagger gate
            return default;
        }

        public void Reset() => _lastMicroStaggerEndTime = -10f;
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **LateUpdate Additive Bone Flinch:** `CoopZombieHitReactionPresenter` caches `HumanBodyBones.UpperChest` (fallback `Spine`) and `HumanBodyBones.Head` once in `Awake()`. In `LateUpdate()` (strictly after Animator evaluation), it applies additive damped-spring Euler offsets only while `_flinchActive == true` (early-outs in `O(1)` when idle across 40 zombies!).
2. **Anti-Stunlock Diminishing Cooldown:** Micro-stagger slows standard zombies to `35%` speed for `0.10 s`, then enforces a `0.35 s` immunity window (`MicroStaggerCooldownSeconds`) so high-RPM SMGs feel punchy without permanently freezing zombies in place.
3. **Zero Active-Cap Leakage:** When a zombie dies, its gameplay collider, `NavMeshAgent`, and active AI slot (`WaveDirectorDomain` 40-zombie cap) are **immediately released on death frame**, while the visual death-collapse/corpse runs inside a fixed-capacity `12`-slot `CoopZombieDeathCorpsePool` (FIFO recycle if `> 12` simultaneous corpses).

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `ZombieHitReactionDomain` (Locational Map & Micro-Stagger Gate)
- **Schedule Window:** Day 1 Morning (`D069`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/ZombieHitReactionDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement locational impulse mapping for every `HitZoneKind`:
     - `Head`: `HeadSnapPitch = -30°`, `SpinePitch = -10°`, `TriggerHeadPop = isLethal`.
     - `LeftArm`: `SpineYaw = +22°` (twists zombie right), `SpinePitch = -8°`.
     - `RightArm`: `SpineYaw = -22°` (twists zombie left), `SpinePitch = -8°`.
     - `Torso` / `ArmorVest`: `SpinePitch = -18°` (chest knockback), scaled by `clamp(damageRatio * 2.5f, 0.5f, 1.35f)`.
     - `LeftLeg` / `RightLeg`: `SpinePitch = +14°` (forward stumble), `TriggerLegStumble = true`, extra `0.14s` micro-stagger.
  2. Implement `MicroStaggerCooldownSeconds = 0.35f` anti-stunlock rule and `HeavyEnemySpeedMultiplier = 0.70f` for Brutes/Signal Husks.
- **Definition of Done:** `.NET 9` tests confirm all 8 `HitZoneKind` mappings and anti-stunlock cooldown math.

### `WP-02` — Procedural Additive Skeletal Hit-Flinch (`CoopZombieHitReactionPresenter`)
- **Schedule Window:** Day 1 Midday (`D069`)
- **Primary Target Surface:** `CoopZombieHitReactionPresenter.cs` (New), `CoopZombieAgent.cs`
- **Concrete Implementation Steps:**
  1. Cache `Animator`, `UpperChest`/`Spine`, `Head`, and `LeftUpperArm`/`RightUpperArm` transforms in `Awake()` (zero runtime `GetBoneTransform` calls).
  2. Expose `ApplyHitReaction(in ZombieHitReactionPlan plan, Vector3 bulletDirectionWorld)` called from `CoopZombieAgent` on every non-lethal hit.
  3. Animate spring-back decay (`0.16–0.22s`, fast attack `25 ms` -> damped exponential release) in `LateUpdate()` with `0 B/frame` GC.
  4. Apply `MicroStagger` speed multiplier cleanly inside `CoopZombieAgent`'s existing locomotion speed calculation without breaking `IsStaggered` (full stagger) or `IsCrawler` states.
- **Definition of Done:** Shooting left arm visibly whips the zombie's right side back; shooting torso punches chest back; leg hits cause visible forward stumble and brief slow.

### `WP-03` — Head-Pop Burst, Limb Severing & `Reduced Gore` Parity
- **Schedule Window:** Day 1 Afternoon (`D069`)
- **Primary Target Surface:** `CoopZombieHitReactionPresenter.cs`, `CoopSeveredLimbPool.cs`, `CoopVfxPoolManager.cs`
- **Concrete Implementation Steps:**
  1. On lethal `HitZoneKind.Head` (or `InstaDismember` active):
     - Collapse `Head` bone localScale to `Vector3.zero` (`_headPopped = true`) immediately on death frame.
     - Emit a directional arterial blood fountain (`12–18` pooled particles via `CoopVfxPoolManager.EmitHeadPopBurst`) + `1` floor blood decal via `RaycastNonAlloc`.
     - Trigger Sonniss wet crunch / skull-pop spatial SFX layered beneath the non-spatial `S032A` Kill Chirp.
  2. On leg dismemberment (`DismemberMask` leg bit set while alive):
     - Launch severed leg via `CoopSeveredLimbPool` with bullet-direction impulse (`3.5–5.5 m/s` + random angular spin) and immediately transition zombie into `ZombieAnimState.Crawl` (`IsCrawler = true`).
  3. **Reduced Gore Parity (`REQ-GORE-001`):** When `Reduced Gore` is enabled, keep `IsCrawler`, micro-stagger, and bone-flinch 100% intact, but substitute crimson blood/head-pop with `ReducedGoreDustColor` spark/ash puff and skip severed limb meshes.
- **Definition of Done:** Headshots physically pop the zombie head with fountain spray; leg shots cleanly produce Crawlers; Reduced Gore preserves 100% gameplay readability.

### `WP-04` — Pooled Death Collapse & Directional Knockback (Eliminate Instant `Destroy`)
- **Schedule Window:** Day 2 Morning (`D070`)
- **Primary Target Surface:** `CoopZombieDeathCorpsePool.cs` (New), `CoopZombieAgent.cs`
- **Concrete Implementation Steps:**
  1. Replace immediate `Destroy(gameObject)` on zombie death in `CoopZombieAgent.cs:1727` with a non-blocking handoff to `CoopZombieDeathCorpsePool`:
     - Immediately disable zombie `Collider`s, `NavMeshAgent`, and active AI tracking so the `WaveDirectorDomain` 40-active-zombie cap and player movement paths clear on frame 0 (`0 ms` collision blockage!).
     - Play directional death animation (`Zombie Death` / `Zombie Dying` weighted by hit direction) OR apply a short `0.28s` directional knockback slide (e.g., `1.8 m` backward on shotgun close-range kill, `0.4 m` on rifle kill) with `Physics.RaycastNonAlloc` wall-stop.
  2. Hold corpse on ground for `1.50 s`, then smoothly sink `0.65 m` into the ground over `0.45 s` (PrimeTween or lightweight struct timer) before returning the visual rig to the pool (resetting `Head.localScale = Vector3.one`).
  3. Enforce hard `12`-corpse FIFO ring-buffer cap so massive grenade multi-kills never spike draw calls.
- **Definition of Done:** Zero zombies vanish instantaneously on kill; zero invisible corpse colliders blocking the player; draw calls stay `<= 150`.

### `WP-05` — Impact Flesh/Bone Spatial Foley & Hit-Stop Micro-Weight
- **Schedule Window:** Day 2 Midday (`D070`)
- **Primary Target Surface:** `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`, `CoopZombieHitReactionPresenter.cs`
- **Concrete Implementation Steps:**
  1. Curate `4–5` short Sonniss flesh-impact and bone-crack clips into `Assets/LastSignal/Audio/CombatFeedback/Impacts/` (`Decompress On Load`, `Force To Mono`).
  2. Play 3D spatialized impact thud at the zombie's hit point (`Tier 5 AmbienceFoley` / `Tier 3`, `maxDistance = 18m`) alongside the local shooter's non-spatial `S032A` hitmarker so close-quarters kills feel visceral and directional.
  3. Add a `0.025 s` (`25 ms`) local-only **Animator freeze ("micro hit-stop")** on the struck zombie's `Animator.speed = 0f` upon lethal shotgun or melee kill before releasing into the death knockback — gives massive Treyarch melee/shotgun impact weight without pausing the player's camera or breaking multiplayer!
- **Definition of Done:** Shotgun and Crowbar kills have unmistakable physical weight with zero player-camera hitching.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D070`)
- **Primary Target Surface:** `S032C_Locational_Reaction_DomainTests.cs`, `S032C_Locational_Reaction_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests for all 8 `HitZoneKind` reactions, anti-stunlock cooldown, heavy enemy scaling, and head-pop trigger conditions.
  2. Write PlayMode tests verifying: `CoopZombieAgent` releases collider & active slot on death frame, `CoopZombieDeathCorpsePool` caps at `12` corpses with clean head-scale reset on recycle, `0 B/frame` steady-state GC across 40 active zombies taking hits.
  3. Run Bucket A CLI checks and hand off exact Unity Test Runner filters to owner.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032C` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Pre-warmed `12`-corpse pool, cached bone transforms, `RaycastNonAlloc`, zero runtime `Instantiate`/`Destroy` on death. |
| **Host AI & Simulation CPU** | **`<= 2.50 ms` (`40` zombies)** | `CoopZombieHitReactionPresenter.LateUpdate()` early-outs via `if (!_flinchActive) return;`. |
| **Draw Calls** | **`<= 150` Draw Calls** | Hard `12`-corpse FIFO cap + `MaterialPropertyBlock` hit-flash (zero material instancing). |
| **Network Bandwidth** | **`+0 B/s` delta** | Reuses existing `HitZoneKind`, `DismemberMask`, and `IsCrawler` replicated state. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032C` |
|---:|---|---|
| 1 | **Pooled Zombie Respawns With Missing Head (`scale == 0`)** | `CoopZombieHitReactionPresenter.ResetVisualState()` restores `Head.localScale = Vector3.one` and zeroes all bone offsets on pool spawn. |
| 2 | **Corpse Blocks Player Kiting Path in Narrow Hallway** | Disable ALL zombie colliders and `NavMeshAgent` on exact death frame before corpse collapse begins. |
| 3 | **Death Knockback Pushes Corpse Through Arena Walls** | Clamp knockback slide using `Physics.RaycastNonAlloc` against `Environment` layer (`0.35m` skin buffer). |
| 4 | **SMG Permanent Stunlock on Boss / Standard Zombie** | Enforce `MicroStaggerCooldownSeconds = 0.35f` and `HeavyEnemySpeedMultiplier = 0.70f`. |
| 5 | **Wave Counter Stuck Waiting for Lingering Corpse** | Decrement `WaveDirectorDomain` alive count on death frame, NEVER on corpse despawn frame. |

## 7. Multi-Bucket Verification Plan

### 7.1 Mandatory CLI Pre-Close & Post-Close Commands (Bucket A)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```

### 7.2 Concrete Sprint Verification Matrix
| Test ID | Bucket | Test Scenario | Pass Assertion |
|---|---|---|---|
| `S032C-T01` | **Bucket A** | Static audits + `.NET 9` `ZombieHitReactionDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032C-T02` | **Bucket B** | Unity EditMode `S032C_Locational_Reaction_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S032C-T03` | **Bucket B** | Unity PlayMode `S032C_Locational_Reaction_PlayModeTests` + `CoopVfxZeroAllocPlayModeTests` | Corpse pool cap `<= 12`, collider off on death frame, `0 B` GC |
| `S032C-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Headshots, Leg shots, Shotgun point-blank) | Visible flinch, head pop + spray, smooth collapse & sink |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Humanoid bone missing on a non-standard zombie prefab | Medium / Medium | Fall back gracefully from `UpperChest` -> `Spine` -> root tilt if `Animator.isHuman == false`. | Disable bone flinch on non-humanoid rig; keep flash + micro-stagger. |
| 12 lingering corpses spiking GPU skinning on Low preset | Low / Medium | Pause corpse `Animator` after `0.85s` collapse finishes so sinking corpse uses static pose. | Reduce `MaxCorpsePoolCap` to `6` on Low quality preset. |
| Wave progression regression if death flow changes | Medium / High | Keep `CoopZombieAgent` death event emission at the exact same call site; only replace `Destroy(gameObject)`. | Revert `Destroy` replacement behind feature flag `UseCorpsePool`. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s032c-locational-zombie-reaction-gore`.
- [ ] Zero `Destroy(gameObject)` instant-vanish deaths remaining in `CoopZombieAgent.cs`.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S032C`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Bullet as Weapon Hit (HitZoneKind)
    participant Agent as CoopZombieAgent
    participant Domain as ZombieHitReactionDomain
    participant React as CoopZombieHitReactionPresenter
    participant Corpse as CoopZombieDeathCorpsePool

    Bullet->>Agent: ApplyDamage(damage, hitZone, hitDir)
    Agent->>Domain: ComputeReaction(hitZone, ratio, isLethal, isHeavy, simTime)
    Domain-->>Agent: ZombieHitReactionPlan
    Agent->>Agent: Apply MicroStagger speed mul (0.10s)
    Agent->>React: ApplyHitReaction(plan, hitDir)
    alt isLethal == true
        Agent->>Agent: Release Collider + NavMesh + Wave Alive Slot
        Agent->>Corpse: SpawnPooledDeath(hitDir, triggerHeadPop)
    end
```

### 10.2 Locational Reaction Tuning Table
| `HitZoneKind` | Spine Pitch | Spine Yaw | Head Snap | Micro-Stagger | Special Outcome |
|---|---|---|---|---|---|
| **Head** | `-10°` | `0°` | `-30°` | `0.10 s` | Lethal -> Head scale `0` + blood fountain |
| **LeftArm** | `-8°` | `+22°` | `-6°` | `0.10 s` | Limb sever on threshold |
| **RightArm** | `-8°` | `-22°` | `-6°` | `0.10 s` | Limb sever on threshold |
| **Torso / Armor** | `-18°` | `0°` | `-8°` | `0.10 s` | Chest punch back |
| **LeftLeg / RightLeg** | `+14°` | `±8°` | `+10°` | `0.14 s` | Forward stumble / Crawler conversion |

## 11. Ready-to-Drop Automated Test Blueprint (`S032C_Locational_Reaction_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032C_Locational_Reaction_DomainTests
    {
        private ZombieHitReactionDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new ZombieHitReactionDomain();
        }

        [Test]
        public void LeftArmHit_TwistsSpineRight_AndRightArmTwistsLeft()
        {
            var leftPlan = _domain.ComputeReaction(HitZoneKind.LeftArm, 0.25f, false, false, 1.0f);
            _domain.Reset();
            var rightPlan = _domain.ComputeReaction(HitZoneKind.RightArm, 0.25f, false, false, 1.0f);

            Assert.Greater(leftPlan.SpineYawDegrees, 0f);
            Assert.Less(rightPlan.SpineYawDegrees, 0f);
        }

        [Test]
        public void LethalHeadshot_TriggersHeadPopAndSharpHeadSnap()
        {
            var plan = _domain.ComputeReaction(HitZoneKind.Head, 0.6f, isLethal: true, isHeavyOrBoss: false, simTime: 2.0f);

            Assert.IsTrue(plan.TriggerHeadPop);
            Assert.LessOrEqual(plan.HeadSnapPitchDegrees, -20f);
        }

        [Test]
        public void MicroStagger_EnforcesAntiStunlockCooldown()
        {
            var first = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.00f);
            var second = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.15f);
            var third = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.50f);

            Assert.Greater(first.MicroStaggerSeconds, 0f);
            Assert.AreEqual(0f, second.MicroStaggerSeconds, "Must not re-stagger inside 0.35s cooldown.");
            Assert.Greater(third.MicroStaggerSeconds, 0f, "Must allow stagger again after cooldown expires.");
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032C` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S032C_Locational_Reaction_DomainTests`
   - PlayMode filter: `S032C_Locational_Reaction_PlayModeTests;CoopVfxZeroAllocPlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Shoot zombies in left arm, right arm, legs, and head — verify distinct directional flinch and leg-stumble / Crawler conversion.
   - Kill 15+ zombies rapidly with grenade/shotgun — verify bodies collapse & linger cleanly, zero collision traps, wave ends cleanly with zero stuck counters.
