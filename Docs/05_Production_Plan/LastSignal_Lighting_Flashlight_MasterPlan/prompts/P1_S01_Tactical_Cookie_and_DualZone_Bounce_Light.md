# MASTER SPRINT PROMPT — P1-S01: Tactical Multi-Ring Reflector Cookie & Proximity-Coupled Bounce Fill Light

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Rendering, Lighting & Gameplay Systems Engineer** working on **Last Signal**, a 4-player Co-op Zombie Survival FPS built on **Unity `6000.5.0f1`** with **URP 17.5.0 (Forward+ `m_RenderingMode: 2`, HDR Enabled, 2048px Additional Lights Cookie & Shadow Atlases)** targeting **macOS Metal** and **Windows D3D11/Vulkan**.

Your mission in **Sprint P1-S01** is to eliminate the flat, sterile "Unity default SpotLight white circle" look currently visible in `CZ_Arena_AshCreek` by upgrading the weapon-mounted tactical flashlight into a **physically convincing dual-zone optical system**—while strictly honoring:
1. `CoopDualRigFlashlightRouter.ActiveSpotLightCount == 1` (active) and `0` (disabled/dead)
2. `CoopUnifiedDualRigPlayModeTests.CountActiveSpotLights(root) <= 1`
3. `S034D_Volumetric_Flashlight_PlayModeTests` optical, culling, range, angle, and cookie lifecycle assertions
4. **`0 B/frame` steady-state GC allocation** across 60 consecutive ticks.

### Verified Codebase Audit (Root Causes Identified)
1. **Flat Cookie Optics (`CoopFlashlightCookieFactory.cs`):**
   - Currently generates a `256x256` single smooth cosine disc (`HotCoreRadius = 0.28f`, `CoronaRingRadius = 0.62f`) where the corona ring amplitude (`0.03f`) is practically invisible. On matte low-poly concrete floors, this renders as an artificial white spotlight blob with zero reflector character.
   - `PC_RPAsset.asset` already allocates a generous `m_AdditionalLightsCookieResolution: 2048` atlas (`m_SupportsLightCookies: 1`), so upgrading the procedural cookie to `512x512` uses only `1/16` of the cookie atlas while quadrupling radial/angular fidelity.
   - Crucially, `S034D_Volumetric_Flashlight_PlayModeTests` checks `Assert.AreEqual(CoopFlashlightCookieFactory.CookieResolution, spot.cookie.width)` dynamically against the constant—it does NOT hardcode `256`.
2. **Missing Close-Range Indirect Wall-Bounce / Spill Fill:**
   - Real weapon-mounted tactical LEDs (SureFire M600 / Streamlight TLR-1 class) emit a focused high-candela hot-spot surrounded by a stepped parabolic reflector corona, a wider peripheral spill halo, and warm diffuse indirect bounce off nearby walls/floors. Without indirect bounce, the transition outside the spot cone collapses harshly into uniform darkness.
   - **CRITICAL CONSTRAINT:** Adding a second `LightType.Spot` child would immediately BREAK `CoopUnifiedDualRigPlayModeTests` (`CountActiveSpotLights(root) <= 1`) and double additional-light shadow cost!
   - **PRODUCTION SOLUTION:** Pair the single shadow-casting `LightType.Spot` (with the upgraded 512x512 multi-zone cookie) with a **local-player-only, non-shadow `LightType.Point` close-range bounce/spill light (`TacticalFlashlightBounce`)**. Because it is a `Point` light with `LightShadows.None`:
     - Zero extra shadow maps,
     - Handled effortlessly by URP Forward+ tile clustering,
     - Preserves `ActiveSpotLightCount == 1` and `CountActiveSpotLights(root) <= 1`,
     - Exposes a clean `SetWallProximityBounce(float proximity01, float forwardOffsetMeters = -1f)` API so Sprint **P2-S04** (`SphereCastNonAlloc`) directly drives realistic wall-proximity bounce swells!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

To keep context tokens tight (~10K–14K tokens) and prevent accidental cross-system regressions across the 825-script repository, adhere strictly to this manifest:

### READ-ONLY CONTEXT (Load ONLY these 5 files before editing)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDomain.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombies/S034D_Volumetric_Flashlight_DomainTests.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopUnifiedDualRigPlayModeTests.cs`
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDualRigIsolationPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightCookieFactory.cs` *(MODIFY)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` *(MODIFY — minimal remote/off bounce suppression sync)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/P1_S01_FlashlightOptics_DomainTests.cs` *(CREATE)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P1_S01_FlashlightOptics_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT open `Assets/ThirdParty/**` or `Docs/06_Implementation_Records/**`.
- Do NOT open or edit `CZ_Arena_AshCreek.unity` YAML.
- Do NOT modify `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` (Phase 2 — `P2-S03`).
- Do NOT modify `ArenaLightingDomain.cs` or `CoopLightingController.cs` (Phase 3 — `P3-S06`).
- Do NOT change any constant in `TacticalFlashlightDomain.cs` (`HipSpotAngleDegrees = 60f`, `AdsSpotAngleDegrees = 42f`, `HipRangeMeters = 30f`, `AdsRangeMeters = 36f`, `GetFogProfile`).
- Do NOT modify `CoopFlashlightFlickerController.cs` or `CoopPlayerController.cs`.

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `CoopFlashlightCookieFactory.cs` — 512x512 Multi-Zone Tactical Reflector Optics
Refactor `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightCookieFactory.cs` while keeping 100% backward compatibility with all existing public constants and method signatures:

1. **Resolution & Texture Creation Contract:**
   - Update `public const int CookieResolution = 512;`
   - Preserve `public const float HotCoreRadius = 0.28f;`, `public const float CoronaRingRadius = 0.62f;`, `public const float EdgeCutoffRadius = 0.96f;`.
   - Keep `TextureFormat.RGBA32`, `mipChain: false`, `linear: true`, `name = "S034D_TacticalFlashlightCookie"`, `hideFlags = HideFlags.DontSave`, `wrapMode = TextureWrapMode.Clamp`, `filterMode = FilterMode.Bilinear`, `anisoLevel = 1`.
   - Keep `DestroyCookie(ref Texture2D cookie)` handling both `Application.isPlaying` (`Object.Destroy`) and EditMode (`Object.DestroyImmediate`).

2. **Multi-Zone Radial Optical Transfer Function (`EvaluateRadialIntensity(float normalizedRadius)`):**
   - Guard: `if (float.IsNaN(normalizedRadius) || float.IsInfinity(normalizedRadius)) return 0f;`
   - Let `float r = Mathf.Abs(normalizedRadius);`
   - Guard: `if (r >= EdgeCutoffRadius) return 0f;`
   - Implement a physically layered 5-zone tactical LED + parabolic reflector intensity profile:
     1. **Zone A — High-Candela Central Hot-Spot (`0.00 .. 0.30`):**
        - Produces a punchy, flat-topped optical center without looking like an unnatural needle:
        ```csharp
        float coreT = Mathf.Clamp01(r / 0.30f);
        float hotCore = 0.72f * Mathf.Pow(0.5f * (1f + Mathf.Cos(coreT * Mathf.PI)), 1.85f);
        ```
     2. **Zone B — Primary Parabolic Reflector Corona Ring (`center = 0.34f`, `halfWidth = 0.085f`, `amplitude = 0.11f`):**
        - Creates the signature crisp optical step ring immediately outside the hot-spot:
        ```csharp
        float primaryCorona = EvaluateRingPulse(r, 0.34f, 0.085f, 0.11f);
        ```
     3. **Zone C — Wide Peripheral Spill Shoulder (`0.00 .. 0.92`):**
        - Illuminates flanking corridor walls and floor edges softly so the beam never feels like a laser cut-out:
        ```csharp
        float spillT = Mathf.Clamp01(r / 0.92f);
        float wideSpill = 0.36f * Mathf.Pow(0.5f * (1f + Mathf.Cos(spillT * Mathf.PI)), 1.25f);
        ```
     4. **Zone D — Secondary Crenellated Bezel Diffraction Ring (`center = 0.66f`, `halfWidth = 0.11f`, `amplitude = 0.055f`):**
        - Adds subtle real-world tactical lens edge character:
        ```csharp
        float bezelRing = EvaluateRingPulse(r, 0.66f, 0.11f, 0.055f);
        ```
     5. **Zone E — Smooth Zero-Border Cutoff Taper (`0.78 .. 0.96`):**
        ```csharp
        float outerFade = 1f;
        if (r > 0.78f)
        {
            float f = Mathf.Clamp01((r - 0.78f) / (EdgeCutoffRadius - 0.78f));
            outerFade = 0.5f * (1f + Mathf.Cos(f * Mathf.PI));
        }
        return Mathf.Clamp01((hotCore + primaryCorona + wideSpill + bezelRing) * outerFade);
        ```
   - Helper `EvaluateRingPulse(float r, float center, float halfWidth, float amplitude)`:
     ```csharp
     float d = Mathf.Abs(r - center);
     if (d >= halfWidth || halfWidth <= 0f) return 0f;
     float t = d / halfWidth;
     return amplitude * 0.5f * (1f + Mathf.Cos(t * Mathf.PI));
     ```

3. **Deterministic Angular Lens Micro-Modulation (`EvaluateAngularLensModulation(float normalizedRadius, float angleRadians)`):**
   - Breaks up sterile mathematical perfection on flat-shaded Synty walls with an ultra-subtle (+/- 3.5% max) crenellated-bezel & lens glass harmonic pattern—100% deterministic, zero `UnityEngine.Random`:
     ```csharp
     public static float EvaluateAngularLensModulation(float normalizedRadius, float angleRadians)
     {
         if (float.IsNaN(normalizedRadius) || float.IsInfinity(normalizedRadius)
             || float.IsNaN(angleRadians) || float.IsInfinity(angleRadians))
             return 1f;

         float r = Mathf.Abs(normalizedRadius);
         if (r <= 0.14f || r >= 0.94f)
             return 1f;

         float innerMask = SmoothRange(r, 0.14f, 0.32f);
         float outerMask = 1f - SmoothRange(r, 0.78f, 0.94f);
         float radialMask = innerMask * outerMask;

         float harmonic =
             0.55f * Mathf.Cos(angleRadians * 6f + 0.4f) +
             0.30f * Mathf.Sin(angleRadians * 10f - 0.9f) +
             0.15f * Mathf.Cos(angleRadians * 14f + 1.7f);

         return 1f + harmonic * 0.035f * radialMask;
     }
     ```
   - Add `public static float EvaluatePixelIntensity(float nx, float ny)`:
     ```csharp
     float radius = Mathf.Sqrt(nx * nx + ny * ny);
     float radial = EvaluateRadialIntensity(radius);
     if (radial <= 0f) return 0f;
     float angle = Mathf.Atan2(ny, nx);
     return Mathf.Clamp01(radial * EvaluateAngularLensModulation(radius, angle));
     ```
   - In `CreateTacticalCookie()`:
     - For pixels on the outermost 2-pixel border (`x <= 1 || x >= CookieResolution - 2 || y <= 1 || y >= CookieResolution - 2`), write exact `new Color32(0, 0, 0, 0)` to guarantee zero clamp bleeding in URP's cookie atlas!
     - Otherwise compute `intensity = EvaluatePixelIntensity(nx, ny)`, convert to `byte value = (byte)Mathf.RoundToInt(intensity * 255f)`, and write `new Color32(value, value, value, value)`.

---

### 3.2 `CoopTacticalFlashlightController.cs` — Primary Spot Calibration & Non-Shadow Bounce/Spill Emitter
Carefully extend `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs`:

1. **Primary SpotLight Calibration (Strict Test Compatibility):**
   - Keep `DefaultBaseIntensity = 210f` (verified `> 100f` by `CoopLightFeelPlayModeTests.L74`).
   - Calibrate `_beamColor` default to warm tactical LED `#FFF3DE` (`new Color(1.0f, 0.953f, 0.871f, 1.0f)`).
   - Keep `_spotLight.spotAngle = state.SpotAngleDegrees;` (`60°` hip, `42°` ADS) and `_spotLight.innerSpotAngle = state.SpotAngleDegrees * 0.40f;` (`24°` hip—squarely inside `S034D`'s `[22..26]` assertion).
   - Keep `_spotLight.range = state.RangeMeters;` (`30m` hip—squarely inside `S034D`'s `[28..32]` assertion).

2. **Close-Range Indirect Bounce / Spill `PointLight` (`TacticalFlashlightBounce`):**
   - Add serialized tuning block:
     ```csharp
     [Header("Proximity Bounce & Spill Fill")]
     [SerializeField] private bool _enableBounceFillLight = true;
     [SerializeField, Range(0f, 12f)] private float _bounceBaseIntensity = 2.4f;
     [SerializeField, Range(0f, 16f)] private float _bounceMaxWallBoostIntensity = 5.2f;
     [SerializeField, Range(1f, 12f)] private float _bounceRangeMeters = 6.5f;
     [SerializeField, Range(0.2f, 2.5f)] private float _bounceForwardOffsetMeters = 0.65f;
     [SerializeField] private Color _bounceTint = new Color(1.0f, 0.925f, 0.805f, 1.0f);
     ```
   - Add cached runtime fields (pre-allocated, 0 GC):
     ```csharp
     private Light _bounceFillLight;
     private Transform _bounceFillTransform;
     private bool _bounceAllowedByQuality = true;
     private bool _bounceSuppressedForRemote;
     private float _wallProximityBounceFactor = 0.25f;
     private float _bounceForwardDistanceOverride = -1f;
     ```
   - Expose read-only inspection properties and Phase 2 / Router hook methods:
     ```csharp
     public Light BounceFillLight => _bounceFillLight;
     public bool IsBounceFillActive => _bounceFillLight != null && _bounceFillLight.enabled;
     public float WallProximityBounceFactor => _wallProximityBounceFactor;

     public void SetWallProximityBounce(float proximity01, float forwardOffsetMeters = -1f)
     {
         _wallProximityBounceFactor = (float.IsNaN(proximity01) || float.IsInfinity(proximity01))
             ? 0.25f
             : Mathf.Clamp01(proximity01);

         if (float.IsNaN(forwardOffsetMeters) || float.IsInfinity(forwardOffsetMeters) || forwardOffsetMeters <= 0f)
             _bounceForwardDistanceOverride = -1f;
         else
             _bounceForwardDistanceOverride = Mathf.Clamp(forwardOffsetMeters, 0.18f, Mathf.Max(0.20f, _bounceForwardOffsetMeters));
     }

     public void SetBounceFillSuppressed(bool suppressed)
     {
         _bounceSuppressedForRemote = suppressed;
         if (suppressed && _bounceFillLight != null && _bounceFillLight.enabled)
             _bounceFillLight.enabled = false;
     }
     ```
   - Create helper `EnsureBounceFillLight()` invoked inside `EnsureLightRigAndCookie()`:
     - Find existing child `"TacticalFlashlightBounce"` under `_lightTransform` (idempotent!) or create new `GameObject("TacticalFlashlightBounce")` parented to `_lightTransform`.
     - Configure `Light`:
       - `type = LightType.Point` *(STRICTLY Point, NEVER Spot—preserves `CountActiveSpotLights(root) <= 1`!)*
       - `shadows = LightShadows.None` *(zero extra shadow-map cost!)*
       - `renderMode = LightRenderMode.Auto`
       - `range = _bounceRangeMeters`
       - `color = _bounceTint`
       - `cullingMask = _spotLight.cullingMask` *(excludes BOTH Legacy ViewModel layer 29 AND `CoopDualRigLayers.FpViewModelMask` so 1P arms never blow out!)*
     - Add `UniversalAdditionalLightData` if missing. Do **NOT** attach `VolumetricAdditionalLight` to the bounce light (prevents spherical fog glow around the player's face!).
     - Place `_bounceFillTransform.localPosition = new Vector3(0f, 0f, _bounceForwardOffsetMeters);`.
   - Per-frame evaluation inside `ApplyEvaluatedState(float dt)` (**strictly 0 B/frame GC**):
     - `bool bounceOn = allowLight && _enableBounceFillLight && _bounceAllowedByQuality && !_bounceSuppressedForRemote && _bounceBaseIntensity > 0.001f;`
     - Update `_bounceFillLight.enabled = bounceOn;` only when changed.
     - When `bounceOn`:
       - `float adsSpillScale = Mathf.Lerp(1.0f, 0.72f, adsAmount01);` *(narrowing into ADS slightly tightens wide peripheral spill)*
       - `float baseBounce = Mathf.Lerp(_bounceBaseIntensity, _bounceMaxWallBoostIntensity, _wallProximityBounceFactor);`
       - `_bounceFillLight.intensity = baseBounce * adsSpillScale * effectiveMultiplier;` *(couples to damage flicker, melee jolt, boss roar surge, and accessibility clamp automatically!)*
       - `_bounceFillLight.range = _bounceRangeMeters;`
       - `_bounceFillLight.color = _bounceTint;`
       - `float resolvedOffset = _bounceForwardDistanceOverride > 0f ? _bounceForwardDistanceOverride : _bounceForwardOffsetMeters;`
       - `_bounceFillTransform.localPosition = new Vector3(0f, 0f, resolvedOffset);`
   - Quality gating inside `ApplyQualityPreset(LightingQualityPreset preset)`:
     - `_bounceAllowedByQuality = preset != LightingQualityPreset.Low;`
     - If `!_bounceAllowedByQuality && _bounceFillLight != null` -> `_bounceFillLight.enabled = false;`.
   - Clean teardown & disable guards:
     - In `OnDisable()`: if `_bounceFillLight != null`, `_bounceFillLight.enabled = false;`.
     - In `SetExternalSocketRouter(...)`: if `forceLightOff && _bounceFillLight != null`, `_bounceFillLight.enabled = false;`.

---

### 3.3 `CoopDualRigFlashlightRouter.cs` — Remote Co-op Bounce Suppression
Update `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` minimally:
- Add `public void SetRemoteAvatarMode(bool isRemoteAvatar)` (default `false`) or infer cleanly when `ApplyVisibilityPlan` runs with `isRemoteAvatar` state:
  - When `_tacticalFlashlight != null`, call `_tacticalFlashlight.SetBounceFillSuppressed(_isRemoteAvatar || !hasActiveEmitter);`.
  - This guarantees that in **4-player Co-op**, only the **Local Player** pays for the 1 extra non-shadow `PointLight` bounce fill, saving 3 Forward+ lights across remote teammates while keeping `LocalFirstPerson` and `LocalThirdPersonDebug` (`F5`) rich and grounded.
- Do NOT alter `ActiveSpotLightCount`, `IsFpConeActive`, `IsTpConeActive`, or any layer assignment behavior.

---

## 4. EDGE CASES & FAILURE-MODE DEFENSES

| Edge Case | Required Handling |
|---|---|
| `S034D` PlayMode `OnDestroy` cookie cleanup | Keep `_cookieTexture` created with `HideFlags.DontSave` and destroyed via `CoopFlashlightCookieFactory.DestroyCookie(ref _cookieTexture)` in `OnDestroy()`. |
| `NaN` / `Infinity` passed to `EvaluateRadialIntensity`, `EvaluateAngularLensModulation`, or `SetWallProximityBounce` | Sanitize every scalar; return `0f` (radial), `1f` (angular), or fallback `0.25f` (proximity). |
| Player dies / enters spectator (`forceLightOff == true`) | Both `_spotLight.enabled` AND `_bounceFillLight.enabled` immediately turn `false`. |
| Quality preset switches `High -> Low -> High` mid-match | `_bounceFillLight` disables immediately on `Low` (while `_spotLight` remains enabled per S033 cross-quality invariant!) and restores seamlessly on `Medium`/`High`. |
| Domain Reload disabled in Editor | Zero new static mutable state introduced. |

---

## 5. REQUIRED AUTOMATED TESTS

### 5.1 EditMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombies/P1_S01_FlashlightOptics_DomainTests.cs`)
Create `[TestFixture]` with:
1. `CookieResolution_Is512_AndOuterTwoPixelBorderIsStrictlyZero`: Calls `CoopFlashlightCookieFactory.CreateTacticalCookie()`, asserts `width == 512`, `height == 512`, `wrapMode == Clamp`, `filterMode == Bilinear`, verifies every pixel where `x <= 1 || x >= 510 || y <= 1 || y >= 510` has `r == 0 && g == 0 && b == 0 && a == 0`, and destroys cleanly.
2. `RadialOpticalProfile_DeliversHotSpot_Corona_Spill_AndZeroCutoff`: Asserts `EvaluateRadialIntensity(0f) > 0.90f`, `EvaluateRadialIntensity(0.34f) > EvaluateRadialIntensity(0.50f)`, `EvaluateRadialIntensity(0.70f) > 0.05f`, `EvaluateRadialIntensity(0.96f) == 0f`, and `EvaluateRadialIntensity(float.NaN) == 0f`.
3. `AngularLensModulation_IsDeterministic_Subtle_AndNeutralAtCenterAndEdge`: Asserts `EvaluateAngularLensModulation(0.05f, 1.2f) == 1f`, `EvaluateAngularLensModulation(0.95f, 1.2f) == 1f`, mid-ring values stay within `[0.95f, 1.05f]`, and repeated calls return identical values.

### 5.2 PlayMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P1_S01_FlashlightOptics_PlayModeTests.cs`)
Create `[TestFixture]` with `[UnityTest]`:
1. `BounceFillLight_IsNonShadowPointLight_ExcludesViewModel_AndPreservesSingleSpotLightInvariant`: Verifies `BounceFillLight != null`, `type == LightType.Point`, `shadows == LightShadows.None`, `cullingMask & vmMask == 0`, `GetComponent("VolumetricAdditionalLight") == null`, and total `LightType.Spot` components under player rig `== 1`.
2. `BounceFillLight_RespondsToWallProximity_Ads_Toggle_FaultFlicker_AndQualityPresets`:
   - `SetWallProximityBounce(1f)` produces strictly higher intensity than `SetWallProximityBounce(0f)`.
   - `SetAdsOverride(1f)` slightly tightens spill compared to `0f` (at equal fault multiplier).
   - `TriggerFault(MeleeHitJolt)` dims bounce light in sync with SpotLight and recovers cleanly.
   - `TryToggle()` disables both lights; re-toggling re-enables both.
   - `ApplyQualityPreset(Low)` disables `BounceFillLight` while keeping `SpotLight.enabled == true`.
3. `SteadyStateTick_With512CookieAndBounceLight_AllocatesZeroBytesPerFrame`: 10 warmup frames + 60 measured ticks calling `TickFlashlight(0.016f)` and `SetWallProximityBounce(0.4f, 0.5f)` -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`.

---

## 6. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 5 files in **READ-ONLY CONTEXT** + the 3 target write files.
2. Implement `CoopFlashlightCookieFactory.cs`, `CoopTacticalFlashlightController.cs`, `CoopDualRigFlashlightRouter.cs`, and both new test files.
3. Refresh Unity AssetDatabase and verify **0 C# compiler errors, 0 warnings**.
4. Run ALL 7 test fixtures via Unity Test Runner and report exact pass/fail counts:
   - `S034D_Volumetric_Flashlight_DomainTests` (EditMode)
   - `P1_S01_FlashlightOptics_DomainTests` (EditMode)
   - `S034D_Volumetric_Flashlight_PlayModeTests` (PlayMode)
   - `P1_S01_FlashlightOptics_PlayModeTests` (PlayMode)
   - `CoopDualRigIsolationPlayModeTests` (PlayMode)
   - `CoopUnifiedDualRigPlayModeTests` (PlayMode)
   - `CoopLightFeelPlayModeTests` (PlayMode)
5. Deliver a concise **Sprint P1-S01 Completion Report** and STOP cleanly before Sprint P1-S02.
