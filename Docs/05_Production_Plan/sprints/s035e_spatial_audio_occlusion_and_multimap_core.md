---
doc_id: LS-PLAN-S035E
sprint_id: S035E
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Gameplay Engineering Track III — Priority #5: 3D Acoustic Occlusion & Multi-Map Core)
days: D093-D094
status: PLANNED
paid_assets: "0 (Steam Audio + Eflatun.SceneReference + VContainer + MessagePipe Open-Source $0)"
target_gate: G3
traceability: [REQ-AUD-002, REQ-ARCH-001, REQ-PERF-001, ADR-008, ADR-012]
---

# `S035E` — 3D Acoustic Occlusion (`Steam Audio`), Type-Safe Scene Routing & Decoupled Service Bus

> **Phase:** P03 — Gameplay Engineering Track III (5 of 5, Priority #5) · **Timeline:** `D093–D094 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** `ValveSoftware/steam-audio` (HRTF + Dynamic Raycast Occlusion ONLY) + `Eflatun.SceneReference` + `hadashiA/VContainer` + `Cysharp/MessagePipe`
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Prepare *Project: Last Signal* for **P04 multi-map production** (`CZ_Arena_AshCreek`, `Pine Ridge Mill`, `Blackwater Clinic`) with two high-impact upgrades:
1. **True Horror 3D Spatial Audio & Wall Occlusion (`Steam Audio`):** Zombie groans, footsteps, and barricade-clawing behind walls or down clinic corridors are accurately binauralized (HRTF) and muffled through geometry via dynamic raycast occlusion—strictly **without baked audio probes** to guarantee 100% Unity 6000 Editor stability.
2. **Resilient Multi-Map & Service Core (`Eflatun.SceneReference` + `VContainer` + `MessagePipe`):** Replace fragile string scene names with GUID-safe `SceneReference` assets and introduce a lightweight, zero-GC scoped DI + pub/sub event bus for decoupled wave, perk, audio, and map-loading services without rewriting existing working MonoBehaviours.

### 1.2 Critical Unity 6 Stability Guardrail (`Steam Audio`)
- **NEVER enable Steam Audio Baked Scenes / Baked Probes** in Unity `6000.x` (known upstream Editor stop-play heap-corruption risk in `Memory::free` when baked probe data is loaded).
- Use **strictly** Steam Audio **HRTF Spatialization + Dynamic Unity Raycast Occlusion/Transmission** guarded behind `#if STEAMAUDIO_ENABLED` so builds remain 100% stable and cleanly portable.

## 2. Entry Criteria & Dependencies
- [ ] `Eflatun.SceneReference` (`https://github.com/starikcetin/Eflatun.SceneReference.git`), `VContainer` (`https://github.com/hadashiA/VContainer.git?path=VContainer/Assets/VContainer`), and `MessagePipe` (`https://github.com/Cysharp/MessagePipe.git?path=src/MessagePipe.Unity/Assets/Plugins/MessagePipe`) installed in `Packages/manifest.json`.
- [ ] Latest `SteamAudio.unitypackage` (with `iplSourceSetInputs` Unity 6 fix) imported under `Assets/Plugins/SteamAudio/` (or guarded via `#if STEAMAUDIO_ENABLED` so code compiles cleanly even before manual `.unitypackage` import).
- [ ] Bucket A static audits + `.NET 9` tests `100% PASS`.
- [ ] Feature branch: `feat/s035e-spatial-audio-multimap-core`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `AcousticOcclusionAndRoutingDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `Eflatun.SceneReference`, `VContainer`, `MessagePipe` `.asmdef`s | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopAcousticOcclusionEmitter.cs` (New), `CoopArenaMapCatalog.cs` (New `ScriptableObject` using `Eflatun.SceneReference`), `CoopMatchLifetimeScope.cs` (New `VContainer` + `MessagePipe` scope), `CoopGameplayEvents.cs` (New `readonly struct` events) | Create | `#if STEAMAUDIO_ENABLED` safe guard; zero baked probes; `0 B/frame` GC |
| **Verification (`Tests`)** | `S035E_Audio_And_Routing_DomainTests.cs`, `S035E_Audio_And_Routing_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Domain Contract
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum ArenaMapId : byte { AshCreek = 0, PineRidgeMill = 1, BlackwaterClinic = 2 }

    public readonly struct AcousticOcclusionResult
    {
        public readonly float LowPassCutoffHz; // 22000 Hz clear -> 950 Hz heavily occluded
        public readonly float VolumeScale01;   // 1.00 clear -> 0.28 heavily occluded
        public readonly bool ShouldSampleRay;

        public AcousticOcclusionResult(float lowPassHz, float volumeScale01, bool shouldSampleRay)
        {
            LowPassCutoffHz = lowPassHz;
            VolumeScale01 = volumeScale01;
            ShouldSampleRay = shouldSampleRay;
        }
    }

    public sealed class AcousticOcclusionAndRoutingDomain
    {
        public const int MaxSimultaneousOccludedVoices = 12;
        public const float ClearCutoffHz = 22000f;
        public const float OccludedCutoffHz = 950f;
        public const float MaxOcclusionCheckDistanceMeters = 32f;

        public static AcousticOcclusionResult EvaluateOcclusion(
            int obstacleHits,
            float distanceMeters,
            int activeVoiceIndex)
        {
            // WP-01: Cap raycast checks to <= 12 closest voices and <= 32m;
            // compute smooth exponential cutoff & volume attenuation per wall hit (0, 1, 2+ walls).
            return default;
        }
    }
}
```

## 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` Pure C# `AcousticOcclusionAndRoutingDomain`:** Implement deterministic wall-hit occlusion math (`0` hits -> `22000 Hz / 1.0x`, `1` hit -> `2600 Hz / 0.58x`, `2+` hits -> `950 Hz / 0.28x`), `<= 12` active occluded voice cap, and `32m` culling distance.
- **`WP-02` Package & `.asmdef` Wiring:** Install `Eflatun.SceneReference`, `VContainer`, and `MessagePipe` via UPM; wire exact `.asmdef` names into `LastSignal.CoopZombies.Runtime.asmdef`; keep Steam Audio calls safely wrapped in `#if STEAMAUDIO_ENABLED` with a built-in URP/Unity `AudioLowPassFilter` fallback when `STEAMAUDIO_ENABLED` is absent.
- **`WP-03` `CoopAcousticOcclusionEmitter`:** Attach to zombie voice/footstep emitters; perform staggered (`0.10s`) `Physics.RaycastNonAlloc` occlusion checks (zero GC!) using `AcousticOcclusionAndRoutingDomain`, driving Steam Audio HRTF/occlusion when enabled or smooth `AudioLowPassFilter` fallback otherwise. Zero baked audio scenes/probes.
- **`WP-04` `CoopArenaMapCatalog` (`Eflatun.SceneReference`):** Create a GUID-safe `ScriptableObject` mapping `ArenaMapId` (`AshCreek`, `PineRidgeMill`, `BlackwaterClinic`) to strongly-typed `SceneReference` fields + `ArenaFogMood` (`S034D`) metadata so map renames never break scene loading.
- **`WP-05` `CoopMatchLifetimeScope` (`VContainer` + `MessagePipe`):** Create an opt-in, lightweight `LifetimeScope` registering `MessagePipe` zero-GC `readonly struct` gameplay events (`ZombieKilledEvent`, `WaveChangedEvent`, `PerkAcquiredEvent`, `FlashlightFaultEvent`) with explicit IL2CPP-safe `RegisterMessageBroker<T>()` calls (zero open-generic reflection!).
- **`WP-06` Verification Suite:** `.NET 9` + EditMode `S035E_Audio_And_Routing_DomainTests.cs` and PlayMode `S035E_Audio_And_Routing_PlayModeTests.cs` verifying occlusion attenuation, `<= 12` voice cap, `VContainer` + `MessagePipe` zero-GC pub/sub dispatch, and `CoopArenaMapCatalog` resolution.

## 5. Performance & Safety Budgets
| Budget Dimension | Hard Ceiling | Enforcement |
|---|---|---|
| **Audio Raycast Budget** | **`<= 12` voices @ `10 Hz`** | `Physics.RaycastNonAlloc` into pre-allocated `RaycastHit[4]`; `0 B/frame` GC. |
| **Unity 6 Crash Prevention** | **Zero baked audio probes** | Strictly HRTF + dynamic raycast occlusion only. |
| **MessagePipe / IL2CPP** | **Zero reflection / `0 B` GC** | `readonly struct` messages + explicit `RegisterMessageBroker<T>()` registration. |

## 6. Verification Plan (Bucket A & Bucket B)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- **Bucket B:** Run Unity EditMode `S035E_Audio_And_Routing_DomainTests` and PlayMode `S035E_Audio_And_Routing_PlayModeTests`.
