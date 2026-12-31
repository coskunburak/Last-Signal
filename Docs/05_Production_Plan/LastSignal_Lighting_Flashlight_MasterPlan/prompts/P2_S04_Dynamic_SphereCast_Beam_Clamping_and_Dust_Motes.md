# MASTER SPRINT PROMPT — P2-S04: Zero-GC SphereCast Beam Clamping, Wall-Bounce Coupling & Volumetric Dust Motes

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Gameplay VFX & Performance Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

Your mission in **Sprint P2-S04** is to complete Phase 2 by adding two interlocking, strictly **`0 B/frame` GC** physical realism systems to the tactical flashlight:
1. **Dynamic `Physics.SphereCastNonAlloc` Beam Clamping & Wall-Bounce Coupling:**
   - Currently, the 8m volumetric cone mesh pokes straight through walls, closed `ShortcutDoor` barricades, and crates whenever the player stands within 1–7 meters of geometry.
   - Using a pre-allocated `RaycastHit[4]` buffer (`Physics.SphereCastNonAlloc`), we detect the closest world occluder (filtering out own player colliders, ViewModel layers, and triggers), smoothly shorten the volumetric cone's `localScale.z` + `_BeamClampUvMax` so zero cone geometry bleeds behind walls, AND feed the real proximity distance directly into Sprint **P1-S01**'s `SetWallProximityBounce(proximity01, safeForwardOffset)`!
   - Result: Approaching a concrete bunker wall smoothly retracts the volumetric cone AND naturally swells warm reflected bounce light onto adjacent walls and floors.
2. **Frustum-Bound Floating Dust Motes (`CoopFlashlightDustMotesPresenter`):**
   - Adds 14–26 tiny, slow-drifting bunker dust specks catching the flashlight air volume in world space (`SimulationSpace = World`, so sweeping the beam reveals stationary suspended dust!).
   - Strictly **local-player only** (never runs on remote Co-op players), **quality-tier gated** (`Low = 0`, `Medium = 14`, `High = 26`), **eye-safe** (spawns `>= 1.35m` ahead of the camera so motes never pop into the 1P lens), **wall-aware** (suppresses emission when beam is clamped `< 1.8m` so motes never spawn behind walls), and **`0 B/frame` GC**.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 4 files)
1. `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` *(updated in P2-S03)*
2. `Assets/LastSignal/Shaders/VFX/Particles/LS_ParticleUnlit.shader` *(verify shader name & blend properties)*
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDualRigIsolationPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/FlashlightBeamClampDomain.cs` *(CREATE — pure C# deterministic hit-distance smoothing, UV clamp mapping, and bounce proximity solver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightDustMotesPresenter.cs` *(CREATE — lightweight local-only world-space dust motes presenter)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY — `SphereCastNonAlloc`, Z-scale/UV clamping, bounce coupling, dust motes orchestration)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` *(MODIFY — propagate `LastBeamClampOutput` Z-scale & `_BeamClampUvMax` to active FP/TP cone)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombies/P2_S04_BeamClamp_DomainTests.cs` *(CREATE)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P2_S04_BeamClampAndDust_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- **NEVER** call `Physics.SphereCastAll` or `Physics.RaycastAll` (managed heap allocations!). MUST use `Physics.SphereCastNonAlloc`.
- Do NOT alter `LastSignal_FlashlightCone.shader` (unless a uniform typo was found in P2-S03).
- Do NOT touch `ArenaLightingDomain.cs`, `CoopLightingController.cs`, or `CZ_Arena_AshCreek.unity`.
- Do NOT alter `localPosition` or `layer` of `FpVolumetricCone` / `TpVolumetricCone` (preserves `CoopDualRigIsolationPlayModeTests`).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `FlashlightBeamClampDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/FlashlightBeamClampDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

1. **Constants:**
   - `public const float DefaultNominalConeLengthMeters = 8.0f;`
   - `public const float MinClampedLengthMeters = 0.45f;`
   - `public const float WallPullbackMarginMeters = 0.08f;`
   - `public const float ShortenSmoothRate = 28.0f;` *(fast retraction—zero wall poke-through!)*
   - `public const float ExtendSmoothRate = 10.0f;` *(fluid open-air expansion)*
   - `public const float BounceProximityNearMeters = 0.85f;`
   - `public const float BounceProximityFarMeters = 6.50f;`
   - `public const float BaselineOpenAirBounce = 0.15f;`
   - `public const float MaxStepSeconds = 0.05f;`

2. **Readonly Struct `BeamClampOutput`:**
   - `public readonly float ClampedLengthMeters;`
   - `public readonly float LengthScaleFactor;` *(clamped `[0.06f, 1.0f]`)*
   - `public readonly float ClampUvMax;` *(clamped `[0.12f, 1.0f]`)*
   - `public readonly float WallProximityBounce01;` *(clamped `[0.0f, 1.0f]`)*
   - `public readonly float SafeBounceForwardOffsetMeters;` *(equals `Min(0.65f, Max(0.18f, ClampedLengthMeters * 0.45f))` so bounce PointLight NEVER pokes behind thin walls!)*

3. **Struct `FlashlightBeamClampState`:**
   - Tracks `_currentLengthMeters`, `_currentBounce01`, `_initialized`.
   - `public void Reset(float nominalLengthMeters = DefaultNominalConeLengthMeters)`
   - `public BeamClampOutput Step(float rawHitDistanceMeters, bool hasHit, float nominalLengthMeters, float dt)`:
     - Sanitizes `dt`, `rawHitDistanceMeters`, `nominalLengthMeters` (defaults to `DefaultNominalConeLengthMeters` if invalid/`<= 0.5f`).
     - `float targetLen = hasHit ? Clamp(rawHitDistanceMeters - WallPullbackMarginMeters, MinClampedLengthMeters, nominal) : nominal;`
     - If `!_initialized || clampedDt <= 0f`: `_currentLengthMeters = targetLen; _initialized = true;`
     - Else: use `ShortenSmoothRate` when `targetLen < _currentLengthMeters` and `ExtendSmoothRate` when expanding (`1 - exp(-rate * clampedDt)`).
     - Target bounce proximity:
       - If `hasHit`: `float u = Clamp01((BounceProximityFarMeters - rawHitDistanceMeters) / (BounceProximityFarMeters - BounceProximityNearMeters));`
         `float targetBounce = BaselineOpenAirBounce + (1f - BaselineOpenAirBounce) * (u * u);` *(quadratic inverse-square feel)*
       - Else: `float targetBounce = BaselineOpenAirBounce;`
     - Smooth `_currentBounce01` at rate `14.0f` so bounce swells organically without popping when crossing a doorway!
     - Compute `scaleFactor = Clamp(_currentLengthMeters / nominal, 0.06f, 1.0f)` and `uvMax = Clamp(scaleFactor, 0.12f, 1.0f)`.
     - Return `BeamClampOutput`.

---

### 3.2 `CoopTacticalFlashlightController.cs` & `CoopDualRigFlashlightRouter.cs` — `SphereCastNonAlloc` Clamping
1. Add pre-allocated buffer & fields to `CoopTacticalFlashlightController.cs`:
   ```csharp
   [Header("Beam Occlusion Clamping & Dust Motes")]
   [SerializeField] private bool _enableBeamOcclusionClamp = true;
   [SerializeField, Range(0.03f, 0.25f)] private float _beamCastRadius = 0.08f;
   [SerializeField] private float _nominalConeLengthMeters = FlashlightBeamClampDomain.DefaultNominalConeLengthMeters;
   [SerializeField] private LayerMask _beamOcclusionMask = ~0;
   [SerializeField] private bool _enableDustMotes = true;

   private readonly RaycastHit[] _beamClampHits = new RaycastHit[4];
   private FlashlightBeamClampState _beamClampState;
   private BeamClampOutput _lastBeamClampOutput;
   private Transform _ownerRootTransform;
   private int _resolvedOcclusionMask;
   private CoopFlashlightDustMotesPresenter _dustMotesPresenter;
   private LightingQualityPreset _activeQualityPreset = LightingQualityPreset.High;
   ```
2. Cache `_ownerRootTransform = _playerController != null ? _playerController.transform : transform.root;` and compute `_resolvedOcclusionMask` once in `EnsureLightRigAndCookie()` by stripping:
   - `1 << 2` (`Ignore Raycast`)
   - `1 << CoopViewModelCameraSetup.ResolveViewModelLayer()`
   - `CoopDualRigLayers.FpViewModelMask`
   - `CoopDualRigLayers.TpLocalBodyMask`
3. Evaluate clamp in `ApplyEvaluatedState(float dt)` (only when `allowLight && _enableBeamOcclusionClamp`, strictly **0 B/frame GC**):
   - Origin: `_lightTransform.position`, Forward: `_lightTransform.forward`.
   - `int count = Physics.SphereCastNonAlloc(origin, _beamCastRadius, forward, _beamClampHits, _nominalConeLengthMeters, _resolvedOcclusionMask, QueryTriggerInteraction.Ignore);`
   - Loop `0 .. count - 1`: skip `collider == null`, skip `distance <= 0.001f`, skip `_ownerRootTransform != null && collider.transform.IsChildOf(_ownerRootTransform)`. Pick minimum valid `distance`.
   - Call `_lastBeamClampOutput = _beamClampState.Step(closestDist, foundHit, _nominalConeLengthMeters, dt);`
   - Forward immediately to P1-S01 bounce light:
     `SetWallProximityBounce(_lastBeamClampOutput.WallProximityBounce01, _lastBeamClampOutput.SafeBounceForwardOffsetMeters);`
   - Apply onto standalone `_coneRenderer` (when not router-owned):
     - `_coneRenderer.transform.localScale = new Vector3(1f, 1f, _lastBeamClampOutput.LengthScaleFactor);`
     - `_coneMpb.SetFloat(ConeClampUvMaxId, _lastBeamClampOutput.ClampUvMax);`
4. Expose `public BeamClampOutput LastBeamClampOutput => _lastBeamClampOutput;` and `public CoopFlashlightDustMotesPresenter DustMotesPresenter => _dustMotesPresenter;`.
5. In `CoopDualRigFlashlightRouter.TickRouterImmediate()`:
   - Read `float lengthScale = _tacticalFlashlight != null ? _tacticalFlashlight.LastBeamClampOutput.LengthScaleFactor : 1f;` (default `1f` when `<= 0f`) and `float uvMax = _tacticalFlashlight != null ? _tacticalFlashlight.LastBeamClampOutput.ClampUvMax : 1f;`.
   - Apply `localScale = new Vector3(1f, 1f, lengthScale)` and `_coneMpb.SetFloat(ConeClampUvMaxId, uvMax)` onto whichever cone (`_fpVolumetricCone` or `_tpVolumetricCone`) is enabled!

---

### 3.3 `CoopFlashlightDustMotesPresenter.cs` — Subtle Frustum-Bound Dust Motes
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightDustMotesPresenter.cs`:
1. **Visual Taste & Restraint:** Dust must NEVER look like snow or clutter FPS aim. Tiny, faint specks (`startSize 0.010..0.024m`, warm soft alpha `0.15f`) drifting gently in **World Space**.
2. **Deterministic Self-Building Setup (`Configure(Transform beamTransform, bool isLocalPlayer, Texture2D optionalSoftDustTexture = null)`):**
   - Idempotently creates child `"FlashlightDustMotes"` under `beamTransform` on `CoopDualRigLayers.DefaultWorldLayer` (clipped naturally by world depth!).
   - Configures `ParticleSystem`:
     - `main.simulationSpace = ParticleSystemSimulationSpace.World`
     - `main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.0f)`
     - `main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f)`
     - `main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.024f)`
     - `main.startColor = new Color(1.0f, 0.953f, 0.871f, 0.16f)`
     - `main.maxParticles = 26`
     - `shape.shapeType = ParticleSystemShapeType.Cone`, `shape.angle = 20f`, `shape.radius = 0.25f`, `shape.length = 5.2f`, `shape.position = new Vector3(0f, 0f, 1.35f)` *(safe 1.35m eye clearance!)*
     - `colorOverLifetime`: smooth gradient alpha `0 -> 1` at `0.20`, hold to `0.72`, `1 -> 0` at `1.0`.
     - `noise`: enabled, `strength = 0.08f`, `frequency = 0.35f`, `scrollSpeed = 0.08f`, `quality = ParticleSystemNoiseQuality.Low`.
   - Configures `ParticleSystemRenderer`:
     - `shadowCastingMode = ShadowCastingMode.Off`, `receiveShadows = false`, `renderMode = ParticleSystemRenderMode.Billboard`.
     - Reuses `LS_ParticleUnlit` (or fallback `"Universal Render Pipeline/Particles/Unlit"`) with additive/soft blend, `ZWrite Off`, and `optionalSoftDustTexture` (or deterministic `32x32` soft radial dot texture with `HideFlags.DontSave` destroyed in `OnDestroy()`!).
3. **Zero-GC Runtime State Update (`SetState(bool beamActive, float intensityMultiplier, float clampedLengthMeters, LightingQualityPreset qualityPreset)`):**
   - If `!_isLocalPlayer || !beamActive || qualityPreset == LightingQualityPreset.Low || clampedLengthMeters < 1.8f`:
     - Set `emission.rateOverTime = 0f` (only when changed!). If `!_isLocalPlayer || qualityPreset == LightingQualityPreset.Low`, stop & clear cleanly.
   - Else:
     - `High`: `maxParticles = 26`, base rate `7.5f`; `Medium`: `maxParticles = 14`, base rate `4.2f`.
     - Scale rate smoothly by `Mathf.Clamp01((clampedLengthMeters - 1.8f) / 3.0f) * Mathf.Clamp01(intensityMultiplier)`.
     - Only write `emission` / `shape.length` when delta exceeds `0.05f` (zero redundant native calls, **0 B/frame GC**!).
   - Expose read-only inspection properties: `IsEmitting`, `CurrentEmissionRate`, `CurrentMaxParticles`, `IsLocalPlayer`.

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombies/P2_S04_BeamClamp_DomainTests.cs`)
1. `Step_RetractsRapidlyOnCloseWall_AndExpandsSmoothlyInOpenAir`
2. `Step_MapsCloseWallToHighBounceAndSafeForwardOffset`
3. `Step_SanitizesNaNInfinityAndNegativeInputs`

### 4.2 PlayMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P2_S04_BeamClampAndDust_PlayModeTests.cs`)
1. `SphereCastClamp_ShortensConeBeforeWallCollider_AndBoostsBounceIntensity`: Spawns wall cube with `BoxCollider` `2.0m` ahead, ticks 20 frames -> asserts `ClampedLengthMeters < 2.1f`, cone `localScale.z < 0.35f`, `BounceFillLight.intensity` strictly greater than open-corridor baseline!
2. `SphereCastClamp_IgnoresSelfPlayerColliders`: Places child BoxCollider on player root `0.5m` ahead -> asserts cone stays unclamped (`> 7.5m`).
3. `DustMotesPresenter_RespectsLocalOwnership_WallClamp_Toggle_AndQualityPresets`: Verifies High/Medium emit for local player, Low emits `0`, flashlight OFF emits `0`, close wall `< 1.8m` emits `0`, remote player emits `0`.
4. `SteadyStateClampAndDustTick_AllocatesZeroBytesPerFrame`: Active wall collider + 10 warmup frames + 60 measured ticks -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 4 read-only files + target write files.
2. Implement `FlashlightBeamClampDomain.cs`, `CoopFlashlightDustMotesPresenter.cs`, wire into `CoopTacticalFlashlightController.cs` and `CoopDualRigFlashlightRouter.cs`, and create both test suites.
3. Verify **0 C# compiler errors, 0 warnings**.
4. Run and pass 100%: `P2_S04` Domain & PlayMode, `P2_S03`, `P1_S01`, `P1_S02`, `S034D`, `CoopDualRigIsolation`, `CoopUnifiedDualRig`.
5. Deliver a concise **Sprint P2-S04 & Phase 2 Completion Report** and STOP before Phase 3.
