---
doc_id: LS-PLAN-S035C
sprint_id: S035C
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Gameplay Engineering Track III — Priority #3: Modular Buildcrafting & Zero-GC Queries)
days: D089-D090
status: PLANNED
paid_assets: "0 (Unity-SerializeReferenceExtensions + Cysharp/ZLinq Open-Source MIT $0)"
target_gate: G3
traceability: [REQ-PROG-002, REQ-COMBAT-003, REQ-PERF-001, ADR-008, ADR-012]
---

# `S035C` — Modular Perk & Pack-a-Punch Effect Pipeline + Zero-GC Spatial Queries (`ZLinq`)

> **Phase:** P03 — Gameplay Engineering Track III (3 of 5, Priority #3) · **Timeline:** `D089–D090 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** `https://github.com/mackysoft/Unity-SerializeReferenceExtensions.git?path=Assets/MackySoft/MackySoft.SerializeReferenceExtensions` + `https://github.com/Cysharp/ZLinq.git`
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Build a scalable, designer-friendly CoD Zombies **Perk, Pack-a-Punch Ammo Mod, and Wave Modifier architecture** with **zero runtime GC allocations**: use **`Unity-SerializeReferenceExtensions`** (`[SerializeReference]` + `[SubclassSelector]`) so every Perk (`Juggernog`, `SpeedCola`, `DoubleTap`, `Deadshot`) and Pack-a-Punch elemental mod (`Incendiary`, `CryoSlow`, `ChainShock`, `ArmorPiercing`) is authored as composable polymorphic C# structs/classes inside a single `ScriptableObject` asset; pair with **`Cysharp/ZLinq`** (`AsValueEnumerable()`) to run grenade AoE, chain-lightning target jumps, and nearest-threat queries at `0 B/frame` GC.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Hardcoded Perk/Upgrade Switches:** Adding each new Perk or Pack-a-Punch elemental effect via `switch (perkId)` bloats player/weapon scripts and slows P04 content iteration.
2. **LINQ GC Trap:** Standard `System.Linq` (`Where`, `OrderBy`, `Take`) allocates enumerators/closures on every explosion or chain-lightning arc, violating `REQ-PERF-001` (`0 B/frame` steady-state GC).

## 2. Entry Criteria & Dependencies
- [ ] `Unity-SerializeReferenceExtensions` and `Cysharp/ZLinq` installed in `Packages/manifest.json` (verify exact resolved `.asmdef` names in `Library/PackageCache/`).
- [ ] `ZLinq` runtime `.asmdef` added ONLY to `LastSignal.CoopZombies.Runtime.asmdef`; `SerializeReferenceExtensions` wired where `[SubclassSelector]` attributes are declared.
- [ ] Bucket A static audits + `.NET 9` tests `100% PASS`.
- [ ] Feature branch: `feat/s035c-modular-perks-zlinq`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `ModularModifierPipelineDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `ZLinq` + `SerializeReferenceExtensions` `.asmdef` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopGameplayModifierAsset.cs` (New `ScriptableObject` with `[SerializeReference, SubclassSelector]`), `ICoopGameplayEffectModule.cs` (New + 6 concrete modules), `CoopZeroGcTargetQueryService.cs` (New `ZLinq` spatial query service) | Create | Zero `System.Linq` in hot paths; `0 B/frame` GC |
| **Verification (`Tests`)** | `S035C_Modular_Pipeline_DomainTests.cs`, `S035C_ZeroGc_Query_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Domain Contract
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum StatModifierTarget : byte { MaxHealth = 0, ReloadSpeed = 1, FireRate = 2, CritMultiplier = 3, MoveSpeed = 4 }
    public enum ElementalModKind : byte { None = 0, Incendiary = 1, CryoSlow = 2, ChainShock = 3, ArmorPiercing = 4 }

    public readonly struct StatAggregateResult
    {
        public readonly float MaxHealthMultiplier;
        public readonly float ReloadSpeedMultiplier;
        public readonly float FireRateMultiplier;
        public readonly float CritMultiplierBonus;
        public readonly float MoveSpeedMultiplier;

        public StatAggregateResult(float hp, float reload, float fireRate, float crit, float move)
        {
            MaxHealthMultiplier = hp;
            ReloadSpeedMultiplier = reload;
            FireRateMultiplier = fireRate;
            CritMultiplierBonus = crit;
            MoveSpeedMultiplier = move;
        }
    }

    public sealed class ModularModifierPipelineDomain
    {
        public const float MaxReloadSpeedCap = 2.00f;
        public const float MaxFireRateCap = 1.65f;
        public const float MaxMoveSpeedCap = 1.35f;
        public const float ChainShockCooldownSeconds = 1.50f;

        public static StatAggregateResult ClampAggregate(
            float hpMult, float reloadMult, float fireRateMult, float critBonus, float moveMult)
        {
            // WP-01: Enforce deterministic hard safety caps against perk stacking exploits
            return default;
        }

        public static bool CanTriggerElementalProc(ElementalModKind kind, float lastProcTime, float simTime)
        {
            // WP-01: Enforce per-element internal cooldown (Incendiary 0.5s, Cryo 0.4s, ChainShock 1.5s, ArmorPiercing 0s)
            return false;
        }
    }
}
```

## 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` Pure C# `ModularModifierPipelineDomain`:** Implement deterministic perk stat stacking caps (`MaxReloadSpeedCap = 2.0x`, `MaxFireRateCap = 1.65x`, `MaxMoveSpeedCap = 1.35x`) and elemental proc internal cooldown gates.
- **`WP-02` Package & `.asmdef` Wiring:** Install `Unity-SerializeReferenceExtensions` and `Cysharp/ZLinq`, inspect `.asmdef` names in `Library/PackageCache/`, wire into `LastSignal.CoopZombies.Runtime.asmdef`.
- **`WP-03` Polymorphic `[SerializeReference]` Perk & Ammo Mod Assets:** Create `ICoopGameplayEffectModule` + 6 concrete `[Serializable]` modules (`StatBoostModule`, `IncendiaryBurnModule`, `CryoSlowModule`, `ChainShockArcModule`, `ArmorPiercingModule`, `VampiricKillHealModule`) selectable via `[SubclassSelector]` dropdown inside `CoopGameplayModifierAsset` (`ScriptableObject`).
- **`WP-04` `CoopZeroGcTargetQueryService` (`ZLinq`):** Implement zero-allocation spatial target queries (`QueryNearestAliveZombies`, `QueryExplosionTargets`, `QueryChainShockJumps`) using `ZLinq` (`AsValueEnumerable()`) writing into caller-provided `Span<T>` / pre-allocated fixed arrays (`0 B/frame` GC).
- **`WP-05` Default Perk & Pack-a-Punch Presets:** Create a lightweight Editor menu helper generating starter `CoopGameplayModifierAsset` presets (`Perk_Vitals`, `Perk_SpeedReload`, `PaP_ChainShock`, `PaP_Incendiary`) under `Assets/LastSignal/Data/Modifiers/`.
- **`WP-06` Verification Suite:** `.NET 9` + EditMode `S035C_Modular_Pipeline_DomainTests.cs` and PlayMode `S035C_ZeroGc_Query_PlayModeTests.cs` verifying stat caps, elemental cooldowns, polymorphic serialization round-trip, and **`0 B` GC** via `GC.GetAllocatedBytesForCurrentThread()` across 100 consecutive `ZLinq` spatial queries.

## 5. Performance & Safety Budgets
| Budget Dimension | Hard Ceiling | Enforcement |
|---|---|---|
| **Spatial Query GC (`ZLinq`)** | **`0 B / query`** | `AsValueEnumerable()` + fixed `Span<T>` buffer; zero `ToList()`/`ToArray()`. |
| **Exploit Prevention** | **Hard stat ceilings** | Enforced in `ModularModifierPipelineDomain.ClampAggregate(...)`. |
| **Inspector Serialization** | **Zero missing-type corruption** | `[SerializeReference]` classes kept in stable `LastSignal.CoopZombies.Runtime` namespace. |

## 6. Verification Plan (Bucket A & Bucket B)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- **Bucket B:** Run Unity EditMode `S035C_Modular_Pipeline_DomainTests` and PlayMode `S035C_ZeroGc_Query_PlayModeTests`.
