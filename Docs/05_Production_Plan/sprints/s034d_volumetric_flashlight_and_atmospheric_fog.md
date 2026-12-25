---
doc_id: LS-PLAN-S034D
sprint_id: S034D
project: Project Last Signal
version: 4.1.0
date: 2026-12-12
language: en
phase: P03 (Game-Feel Track II — Atmospheric Lighting & Volumetric Polish)
days: D083-D084
status: PLANNED
paid_assets: "0 (CristianQiu/Unity-URP-Volumetric-Light Open-Source UPM $0)"
target_gate: G3
traceability: [REQ-VIS-003, REQ-COMBAT-004, REQ-PERF-001, ADR-002, ADR-008, ADR-012]
---

# `S034D` — Volumetric Tactical Flashlight & Atmospheric Fog (`URP 17.5 Forward+`)

> **Phase:** P03 — Black Ops Game-Feel Track II (4 of 4) · **Timeline:** `D083–D084 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Open-Source UPM `https://github.com/CristianQiu/Unity-URP-Volumetric-Light.git` (Unity 6 URP Render Graph & Forward+ native)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0 Forward+` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Deliver authentic *Call of Duty: Zombies / Sker Ritual* **volumetric tactical flashlight shafts and atmospheric arena fog** in **Unity 6 URP 17.5 Forward+** at `$0` cost using `CristianQiu/Unity-URP-Volumetric-Light`: the player's weapon-mounted flashlight casts a physically lagged, cookie-shaped beam that slices through dusty night air with real-time volumetric shadows (zombies stepping across the beam cast moving shadow shafts), tightens focus smoothly during ADS, flickers briefly under melee hit trauma or boss roars, and respects `0 B/frame` steady-state GC and `p95 <= 16.67 ms` performance budgets.

### 1.2 Root-Cause Diagnosis in Current Codebase
With `S032A–S032F` (gunplay/feedback) and `S034A–S034C` (camera trauma, UGUI shaders, kinetic typography) in place, nocturnal arena combat still lacks **volumetric lighting depth**:
1. **Flat Spotlight Without Air Scattering:** Standard URP Spot Lights illuminate surfaces but leave the air completely sterile, losing the horror tension and spatial readability of zombies emerging from darkness.
2. **Rigid Camera-Glued Light Feel:** Parenting a flashlight directly to `_playerCamera` with zero lag feels artificial; a real weapon-mounted tactical light follows the player's aim with subtle angular spring lag (`~12–16 rad/s`) and tightens its cone during ADS.
3. **Missing Realistic Lens Falloff (Light Cookie):** A uniform spotlight circle looks synthetic; a procedural `256x256` tactical LED Light Cookie (hot-spot center + subtle optic ring + soft spill) transforms the beam with zero external texture purchases.
4. **URP Render Graph & Forward+ Pitfall:** `Unity-URP-Volumetric-Light` requires `Transparent Receive Shadows` enabled on `PC_Renderer.asset` (upstream Issue #10) and `VolumetricAdditionalLight` attached to each contributing Spot/Point light; unbudgeted volumetric step counts or unthrottled lights would breach `p95 <= 16.67 ms`.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-VIS-003` (Atmospheric Clarity & Night Readability), `REQ-COMBAT-004` (Combat Feedback), `REQ-PERF-001` (`0 B/frame` GC, `p95 <= 16.67 ms`) |
| **Governing ADRs** | `ADR-002` (New Input System — zero legacy `UnityEngine.Input`), `ADR-008` (Modular Decomposition), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Local 1P tactical flashlight + local URP volumetric fog pass; remote player flashlight state optional bool (`+0 B/s` steady-state in solo) |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S034C` (TMPEffects Kinetic Typography) · Next: `P04` Art & Map Production (`Ash Creek`, `Pine Ridge Mill`, `Blackwater Clinic`) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S034C Verified"] --> Pkg["Install Unity-URP-Volumetric-Light (UPM Git URL)"]
    Pkg --> URP["Wire PC_Renderer.asset + DefaultVolumeProfile.asset"]
    URP --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S034D: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `https://github.com/CristianQiu/Unity-URP-Volumetric-Light.git` installed in `Packages/manifest.json` (verify exact resolved package name & `.asmdef` inside `Library/PackageCache/` before editing `.asmdef` files).
- [ ] Volumetric runtime `.asmdef` added ONLY to `LastSignal.CoopZombies.Runtime.asmdef` (NEVER to `LastSignal.CoopZombies.Domain.asmdef`).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s034d-volumetric-flashlight-fog`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `TacticalFlashlightDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` (ZERO UnityEngine / URP references!) |
| **URP Rendering Settings** | `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset`, `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset` | Extend | Add `VolumetricFogRendererFeature` to `PC_Renderer.asset`; enable `Transparent Receive Shadows`; add `Volumetric Fog` override to `DefaultVolumeProfile.asset` |
| **Input Actions** | `Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions` | Extend (if `ToggleFlashlight` missing) | Bind `Keyboard/f` and `Gamepad/dpad/up` via New Input System ONLY |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add exact volumetric runtime `.asmdef` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopFlashlightCookieFactory.cs` (New), `CoopTacticalFlashlightController.cs` (New), `CoopVolumetricAtmosphereDirector.cs` (New), `CoopPlayerController.cs` (Minimal toggle input hook `<= +15 LOC`) | Create / Extend | `0 B/frame` steady-state GC; procedural cookie destroyed in `OnDestroy()`; `CoopPlayerController` net growth `<= +15 LOC` |
| **Verification (`Tests`)** | `S034D_Volumetric_Flashlight_DomainTests.cs`, `S034D_Volumetric_Flashlight_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine or URP references
namespace LastSignal.CoopZombies.Domain
{
    public enum FlashlightFaultKind : byte
    {
        None = 0,
        MeleeHitJolt = 1,     // 0.18s sharp micro-flicker on zombie melee damage
        BossRoarSurge = 2,    // 0.45s unstable voltage dip on Signal Husk / Howler roar
        PowerOutagePulse = 3  // 0.70s dramatic wave-transition dim/recover
    }

    public enum ArenaFogMood : byte
    {
        AshCreekIndustrial = 0, // Warm-gray dusty industrial depot haze
        PineRidgeForest = 1,    // Cold blue-slate nocturnal forest mist
        BlackwaterClinic = 2    // Claustrophobic clinical green-gray interior dust
    }

    public readonly struct FlashlightOutputState
    {
        public readonly bool IsEnabled;
        public readonly float IntensityMultiplier; // 0..1.25 (includes ADS focus & flicker dip)
        public readonly float SpotAngleDegrees;    // Hip 48° -> ADS 34°
        public readonly float RangeMeters;         // Hip 28m -> ADS 36m
        public readonly float VolumetricScatter;   // 0..1.0 contribution to URP volumetric fog

        public FlashlightOutputState(
            bool isEnabled,
            float intensityMultiplier,
            float spotAngleDegrees,
            float rangeMeters,
            float volumetricScatter)
        {
            IsEnabled = isEnabled;
            IntensityMultiplier = intensityMultiplier;
            SpotAngleDegrees = spotAngleDegrees;
            RangeMeters = rangeMeters;
            VolumetricScatter = volumetricScatter;
        }
    }

    public readonly struct ArenaFogProfileSpec
    {
        public readonly float Density;
        public readonly float Anisotropy;        // 0.55..0.75 for crisp forward flashlight shafts
        public readonly float Scattering;
        public readonly float MaxDistanceMeters; // Hard distance cap for GPU budget

        public ArenaFogProfileSpec(float density, float anisotropy, float scattering, float maxDistanceMeters)
        {
            Density = density;
            Anisotropy = anisotropy;
            Scattering = scattering;
            MaxDistanceMeters = maxDistanceMeters;
        }
    }

    /// <summary>
    /// Deterministic state machine for weapon-mounted tactical flashlight beam focus,
    /// combat fault flicker, photosensitivity safety, and per-map volumetric fog presets.
    /// </summary>
    public sealed class TacticalFlashlightDomain
    {
        public const float HipSpotAngleDegrees = 48f;
        public const float AdsSpotAngleDegrees = 34f;
        public const float HipRangeMeters = 28f;
        public const float AdsRangeMeters = 36f;
        public const float MinToggleCooldownSeconds = 0.12f;

        private bool _isOn = true;
        private float _lastToggleTime = -10f;
        private FlashlightFaultKind _activeFault = FlashlightFaultKind.None;
        private float _faultEndTime = -1f;
        private float _faultDuration = 0f;

        public bool IsOn => _isOn;

        public bool TryToggle(float simTime)
        {
            // WP-01: Enforce 0.12s anti-spam debounce and flip _isOn
            return false;
        }

        public void SetEnabled(bool enabled)
        {
            _isOn = enabled;
        }

        public void TriggerFault(FlashlightFaultKind kind, float simTime)
        {
            // WP-01: Start deterministic fault window (MeleeHit 0.18s, BossRoar 0.45s, Outage 0.70s)
        }

        public FlashlightOutputState Evaluate(
            float simTime,
            float adsAmount01,
            bool disableFlickerAccessibility)
        {
            // WP-01: Compute deterministic spot angle, range, intensity, and flicker dip
            // When disableFlickerAccessibility == true, suppress rapid flicker cleanly (min 0.85x gentle dip)
            return default;
        }

        public static ArenaFogProfileSpec GetFogProfile(ArenaFogMood mood)
        {
            // WP-01: Return tuned URP volumetric fog presets per map
            return default;
        }

        public void Reset(bool startEnabled = true)
        {
            _isOn = startEnabled;
            _lastToggleTime = -10f;
            _activeFault = FlashlightFaultKind.None;
            _faultEndTime = -1f;
            _faultDuration = 0f;
        }
    }
}
```

### 3.3 Assembly & Rendering Invariants
1. **Single Volumetric Spotlight Budget:** Only the local player's weapon-mounted flashlight (plus at most `2` static hero arena floodlights per map) may carry `VolumetricAdditionalLight`. Never attach `VolumetricAdditionalLight` to muzzle flash point lights or transient VFX lights.
2. **Forward+ & Render Graph First:** Enable `VolumetricFogRendererFeature` on `PC_Renderer.asset` ONLY (keep `Mobile_Renderer.asset` clean). Verify `Transparent Receive Shadows = true` on `PC_Renderer.asset` so volumetric shadows never silently disappear.
3. **Procedural Cookie Memory Hygiene:** `CoopFlashlightCookieFactory` creates ONE shared `256x256` `Texture2D` (R8/RGBA32, `MipChain = false`, `Clamp` wrap) and destroys it cleanly in `OnDestroy()`. Zero per-frame texture writes or allocations.
4. **Photosensitivity Accessibility:** When `DisableFlashlightFlicker` is enabled (or `CameraMotionScale == 0f`), combat fault triggers MUST NOT strobe; they apply at most a gentle, smooth `0.85x` dim without rapid oscillation.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `TacticalFlashlightDomain` & Map Fog Profiles
- **Schedule Window:** Day 1 Morning (`D083`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `TryToggle(simTime)` with `0.12s` debounce (`MinToggleCooldownSeconds`).
  2. Implement `TriggerFault(kind, simTime)` with deterministic windows:
     - `MeleeHitJolt`: `0.18s` (sharp dip to `0.25x` then crisp snap-back).
     - `BossRoarSurge`: `0.45s` (two deterministic low-voltage dips).
     - `PowerOutagePulse`: `0.70s` (smooth brownout to `0.15x` and warm recovery).
  3. Implement `Evaluate(simTime, adsAmount01, disableFlickerAccessibility)`:
     - Lerp `SpotAngleDegrees` from `48°` (hip) to `34°` (ADS), `RangeMeters` from `28m` to `36m`, and `IntensityMultiplier` from `1.00x` to `1.18x` during ADS focus.
     - If `disableFlickerAccessibility` is true, clamp fault dips smoothly to `[0.85f, 1.0f]` with zero rapid strobing.
  4. Implement `GetFogProfile(ArenaFogMood)` for `AshCreekIndustrial`, `PineRidgeForest`, and `BlackwaterClinic` with `MaxDistanceMeters <= 60m` and `Anisotropy` in `[0.60, 0.72]`.
- **Definition of Done:** `.NET 9` unit tests verify toggle debounce, ADS focus interpolation, all 3 fault curves, accessibility clamp, and fog profiles.

### `WP-02` — UPM Package Installation, `.asmdef` & URP `PC_Renderer.asset` Wiring
- **Schedule Window:** Day 1 Midday (`D083`)
- **Primary Target Surface:** `Packages/manifest.json`, `LastSignal.CoopZombies.Runtime.asmdef`, `PC_Renderer.asset`, `DefaultVolumeProfile.asset`
- **Concrete Implementation Steps:**
  1. Add `"com.cristianqiu.urp-volumetric-light"` (or exact package name from `package.json`) via `"https://github.com/CristianQiu/Unity-URP-Volumetric-Light.git"` in `Packages/manifest.json`.
  2. Inspect the resolved package's `Runtime/*.asmdef` and add its exact assembly name ONLY to `LastSignal.CoopZombies.Runtime.asmdef` (NEVER to `Domain.asmdef`).
  3. On `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset`:
     - Add the package's `VolumetricFogRendererFeature` to `m_RendererFeatures`.
     - Ensure `Transparent Receive Shadows` is enabled on the URP Renderer asset.
  4. On `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset`:
     - Add the `Custom -> Volumetric Fog` volume override with nocturnal baseline values (Density `0.028`, Anisotropy `0.66`, Max Distance `55m`, Distance-attenuated so distant silhouettes stay readable).
- **Definition of Done:** Project compiles with `0` errors/warnings in Unity `6000.5.0f1` URP Render Graph Forward+.

### `WP-03` — Procedural Tactical Light Cookie (`CoopFlashlightCookieFactory`)
- **Schedule Window:** Day 1 Afternoon (`D083`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightCookieFactory.cs` (New)
- **Concrete Implementation Steps:**
  1. Generate a deterministic `256x256` radial tactical LED cookie `Texture2D` (hot center core `r < 0.28`, subtle bright optic corona ring at `r ~ 0.62`, smooth cosine edge falloff to `0` at `r = 0.96` so zero hard square borders ever appear).
  2. Configure `wrapMode = TextureWrapMode.Clamp`, `filterMode = FilterMode.Bilinear`, `anisoLevel = 1`.
  3. Provide `DestroyCookie(ref Texture2D cookie)` called from `OnDestroy()` so zero leaked textures occur across scene reloads or tests.
- **Definition of Done:** Cookie texture renders crisp realistic flashlight falloff with zero square-edge clipping and zero memory leak.

### `WP-04` — Weapon-Mounted `CoopTacticalFlashlightController`
- **Schedule Window:** Day 2 Morning (`D084`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` (New), `CoopPlayerController.cs` (`<= +15 LOC`)
- **Concrete Implementation Steps:**
  1. Create `CoopTacticalFlashlightController` managing a child `Light` (`LightType.Spot`, `LightShadows.Soft`, `renderMode = Auto`, procedural cookie assigned) + `VolumetricAdditionalLight` component (configured for crisp scattering without blowing out close walls).
  2. Apply smooth **angular spring lag** (`Quaternion.Slerp` with frame-rate-independent exponential decay `1 - exp(-15 * dt)`) relative to the player camera look direction + subtle vertical offset (`(-0.14m, -0.10m, +0.22m)` in camera space) so the beam feels mounted to the weapon rail rather than glued to the player's nose!
  3. Wire New Input System `ToggleFlashlight` action (`F` / `D-Pad Up`) cleanly (zero legacy `UnityEngine.Input`), triggering a crisp mechanical switch click audio cue when toggled.
  4. Subscribe null-safely to player damage intake -> `TriggerFault(MeleeHitJolt)` and Boss/Howler roar -> `TriggerFault(BossRoarSurge)`.
- **Definition of Done:** Flashlight toggles crisply, lags organically with aim/weapon sway, tightens on ADS, casts volumetric shafts & zombie shadows, and allocates `0 B/frame` steady-state GC.

### `WP-05` — `CoopVolumetricAtmosphereDirector` & Quality Tier Scaling
- **Schedule Window:** Day 2 Midday (`D084`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVolumetricAtmosphereDirector.cs` (New)
- **Concrete Implementation Steps:**
  1. Create a lightweight scene director that locates the active `Volume` (`DefaultVolumeProfile` / scene volume) and caches the `VolumetricFogVolumeComponent` reference once in `Awake()` (zero per-frame `TryGet` or `FindObjectOfType`!).
  2. Expose `ApplyArenaMood(ArenaFogMood mood, float transitionDuration)` to smoothly cross-fade fog density, tint, and anisotropy for `AshCreekIndustrial`, `PineRidgeForest`, and `BlackwaterClinic`.
  3. Expose `SetQualityTier(int tier)` (`0 = Off/Low`, `1 = Balanced Medium`, `2 = High`) so low-end GPUs cleanly disable the volumetric pass and maintain `p95 <= 16.67 ms`.
- **Definition of Done:** Zero per-frame allocations; clean runtime toggle between quality tiers and map moods.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D084`)
- **Primary Target Surface:** `S034D_Volumetric_Flashlight_DomainTests.cs`, `S034D_Volumetric_Flashlight_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests verifying `TryToggle` debounce, Hip vs ADS cone/range/intensity focus, `MeleeHitJolt`/`BossRoarSurge`/`PowerOutagePulse` curves, `disableFlickerAccessibility` clamp, and all 3 `ArenaFogMood` profiles.
  2. Write Unity PlayMode tests verifying `CoopTacticalFlashlightController` creates & destroys its procedural cookie cleanly, attaches `VolumetricAdditionalLight`, responds to toggle + fault events, and allocates `0 B/frame` steady-state GC.
- **Definition of Done:** `100%` Bucket A pass; owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S034D` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Cached `Light`, `VolumetricAdditionalLight`, and `VolumetricFogVolumeComponent` refs; zero per-frame allocations. |
| **GPU Volumetric Pass Cost** | **`<= 1.2 ms / frame` (1080p PC)** | Max fog distance capped at `55–60 m`; max `1` dynamic spotlight (`Flashlight`) + `<= 2` static hero volumetric lights; `Low` quality tier disables pass. |
| **VRAM Overhead** | **`<= 256 KB` (Cookie)** | Single `256x256` procedural `Texture2D` destroyed in `OnDestroy()`. |
| **Network Bandwidth** | **`+0 B/s` steady-state** | Purely local rendering; optional future 1-bit sync on toggle only. |
| **Draw Call Budget** | **`<= +2` draw calls** | Volumetric pass runs as a single URP Render Graph fullscreen pass in `Forward+`. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S034D` |
|---:|---|---|
| 1 | **Volumetric Shadows Not Visible in Unity 6 URP** | Explicitly verify `Transparent Receive Shadows = true` on `PC_Renderer.asset` and `Shadow Type = Soft Shadows` on the flashlight `SpotLight`. |
| 2 | **Close-Wall Overexposure / Whiteout** | Offset spotlight origin `(-0.14m, -0.10m, +0.22m)` and tune near-clip fade / scattering so aiming at a wall `0.5m` away never blinds the player. |
| 3 | **Transparent Smoke / Blood Blending Artifact** | Keep ambient fog density subtle (`0.022–0.032`) and rely on directional spotlight anisotropy (`0.65`) so `CandleSmoke01` and `Vefects` blood VFX remain sharp and readable. |
| 4 | **Rapid Toggle Audio / Flicker Spam** | `TacticalFlashlightDomain.MinToggleCooldownSeconds = 0.12f` debounces rapid key mashing. |
| 5 | **Photosensitive Player Comfort** | `DisableFlashlightFlicker` setting removes all high-frequency fault flicker while preserving gameplay visibility. |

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
| `S034D-T01` | **Bucket A** | Static audits + `.NET 9` `TacticalFlashlightDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S034D-T02` | **Bucket B** | Unity EditMode `S034D_Volumetric_Flashlight_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S034D-T03` | **Bucket B** | Unity PlayMode `S034D_Volumetric_Flashlight_PlayModeTests` | Toggle, ADS focus, cookie cleanup, `VolumetricAdditionalLight` wired, `0 B` GC |
| `S034D-T04` | **Manual Visual QA** | Play `CZ_Arena_AshCreek` in dark lighting, toggle `F`, ADS, let zombie cross beam | Crisp volumetric shaft, moving zombie shadow cut, smooth lag, `p95 <= 16.67 ms` |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Upstream `Unity-URP-Volumetric-Light` API naming differences in Unity `6000.5.0f1` | Medium / Medium | Inspect resolved package `.asmdef` and `Runtime/*.cs` inside `Library/PackageCache/` before writing runtime code. | Isolate all package types inside `CoopVolumetricAtmosphereDirector.cs` and `CoopTacticalFlashlightController.cs`. |
| GPU frame time spike on integrated GPUs | Medium / Medium | Default `MaxDistanceMeters <= 55m` and provide instant `SetQualityTier(0)` disable path. | Disable `VolumetricFogRendererFeature` on `PC_Renderer.asset` (spot light + cookie still work cleanly!). |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s034d-volumetric-flashlight-fog`.
- [ ] `PC_Renderer.asset` has `VolumetricFogRendererFeature` + `Transparent Receive Shadows` enabled; `DefaultVolumeProfile.asset` has nocturnal `Volumetric Fog` override.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors and `p95 <= 16.67 ms` in `CZ_Arena_AshCreek`.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S034D`)

### 10.1 Runtime Data & Rendering Flow
```mermaid
sequenceDiagram
    autonumber
    participant Input as New Input System (F / D-Pad Up)
    participant Ctrl as CoopTacticalFlashlightController
    participant Domain as TacticalFlashlightDomain
    participant Light as SpotLight + Cookie + VolumetricAdditionalLight
    participant URP as URP 17.5 Forward+ VolumetricFogRendererFeature

    Input->>Ctrl: ToggleFlashlight performed
    Ctrl->>Domain: TryToggle(simTime)
    Ctrl->>Domain: Evaluate(simTime, ads01, noFlicker)
    Domain-->>Ctrl: FlashlightOutputState (angle, range, intensity)
    Ctrl->>Light: Update SpotLight + smooth spring lag + volumetric scatter
    Light->>URP: Render Graph Forward+ volumetric beam & shadow shafts
```

### 10.2 Map Volumetric Fog Calibration Table
| `ArenaFogMood` | Density | Anisotropy | Scattering | Max Distance (`m`) | Visual Identity |
|---|---|---|---|---|---|
| **AshCreekIndustrial** | `0.028` | `0.66` | `0.85` | `55 m` | Dusty industrial night haze, warm-gray street smoke |
| **PineRidgeForest** | `0.034` | `0.68` | `0.90` | `60 m` | Cold blue-slate nocturnal lumber-mill mist |
| **BlackwaterClinic** | `0.030` | `0.62` | `0.80` | `42 m` | Claustrophobic indoor dust shafts in dark corridors |

## 11. Ready-to-Drop Automated Test Blueprint (`S034D_Volumetric_Flashlight_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034D_Volumetric_Flashlight_DomainTests
    {
        private TacticalFlashlightDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new TacticalFlashlightDomain();
        }

        [Test]
        public void TryToggle_RespectsDebounceCooldown()
        {
            Assert.IsTrue(_domain.IsOn);
            Assert.IsTrue(_domain.TryToggle(1.00f));
            Assert.IsFalse(_domain.IsOn);
            Assert.IsFalse(_domain.TryToggle(1.05f));
            Assert.IsFalse(_domain.IsOn);
            Assert.IsTrue(_domain.TryToggle(1.20f));
            Assert.IsTrue(_domain.IsOn);
        }

        [Test]
        public void Evaluate_TightensBeamAndExtendsRangeInAds()
        {
            var hip = _domain.Evaluate(1.0f, adsAmount01: 0f, disableFlickerAccessibility: false);
            var ads = _domain.Evaluate(1.0f, adsAmount01: 1f, disableFlickerAccessibility: false);

            Assert.Less(ads.SpotAngleDegrees, hip.SpotAngleDegrees);
            Assert.Greater(ads.RangeMeters, hip.RangeMeters);
            Assert.Greater(ads.IntensityMultiplier, hip.IntensityMultiplier);
        }

        [Test]
        public void AccessibilityDisableFlicker_PreventsDeepStrobeDip()
        {
            _domain.TriggerFault(FlashlightFaultKind.MeleeHitJolt, simTime: 2.0f);
            var safe = _domain.Evaluate(2.05f, adsAmount01: 0f, disableFlickerAccessibility: true);
            Assert.GreaterOrEqual(safe.IntensityMultiplier, 0.85f);
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S034D` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S034D_Volumetric_Flashlight_DomainTests`
   - PlayMode filter: `S034D_Volumetric_Flashlight_PlayModeTests`
3. **Live Visual & Frame-Time QA (`CZ_Arena_AshCreek`):**
   - Press `F` to toggle flashlight, sweep across arena pillars/zombies, ADS to verify cone focus, take a zombie hit to confirm brief flicker, and verify `p95 <= 16.67 ms`.
