# MASTER SPRINT PROMPT — P3-S06: Enclosed Bunker Dark Ambient Calibration, HDR Emissive Contrast & Dynamic 1P ViewModel Fill Balance

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Lighting Artist & Rendering Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

With `CZ_Arena_AshCreek.unity` now enclosed under `Environment_BunkerCeiling_Temp` (Sprint P3-S05), your mission in **Sprint P3-S06** is to eliminate the two remaining causes of the flat, washed-out blue look visible in our screenshots:
1. **Over-Lit Blue Ambient Baseline (`ArenaLightingDomain.cs` & `CoopS033LightingAuthoringMenu.cs`):**
   - `PowerOffSpec` currently configures `ambientIntensity = 1.10f`, `ambientColor = #18202B`, `moonlightIntensity = 0.52f`, and `postExposure = 0.28f`—making `POWER: OFFLINE` look like uniformly lit twilight instead of an ominous flashlight-driven survival horror bunker!
   - Furthermore, default skybox reflection intensity leaks bright sky reflections onto metallic low-poly surfaces even inside an enclosed room.
2. **Glowing Blue 1P Arms (`CoopViewModelCameraRig.cs`):**
   - `_viewModelFillLight` is currently a constant cool blue-white PointLight `(0.86, 0.88, 0.92)` at `intensity = 0.42f` positioned `(-0.22, 0.24, 0.16)` right above the weapon—causing the starter blue arms/gloves to glow brightly even when the player turns off their flashlight in total darkness!

### Production Aesthetic Target (Synty POLYGON Horror Readiness)
- Unlit bunker corners drop into **deep, moody obsidian-slate shadows** (`#0B0D12` ambient, `#06080B` fog) where the player truly relies on their tactical flashlight.
- `EmergencySconces` (`#FFB35C` warm amber) and `EmergencyExitSigns` (`#FF2222` HDR red) create **distinct warm pools of architectural landmarks** separated by real shadow corridors—instantly breaking flat greybox uniformity.
- `Stalker` cyan eyes (`LP_Stalker_CyanEye`) and Zombie HDR red eyes (`M_ZombieEyes_HDR_Red`) pierce the darkness dramatically, peaking during `Blackout`.
- The 1P ViewModel weapon & hands remain **subtly grounded in darkness** (`intensity = 0.08f` cool-neutral rim floor when flashlight is OFF) and **organically catch warm reflected bounce light** (`0.16f .. 0.26f`) when the tactical flashlight is ON and approaching concrete walls!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 3 files)
1. `Assets/LastSignal/Scripts/Tests/CoopZombies/S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/UrpLightingParityAuditTests.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraSetup.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs` *(MODIFY — calibrated dark enclosed bunker specs)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` *(MODIFY — enclosed sky/reflection hygiene + dark camera clear color)*
3. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` *(MODIFY — sconce/exit-sign pool contrast + re-author all 5 VolumeProfiles & save `CZ_Arena_AshCreek.unity`)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs` *(MODIFY — grounded base darkness rim + dynamic flashlight bounce fill API)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY — zero-GC push of effective intensity + wall proximity bounce into cached `CoopViewModelCameraRig`)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P3_S06_DarkAmbientAndViewModelFill_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT break ANY `S033` or `UrpLightingParityAuditTests` invariant:
  - `Blackout` fog density MUST remain strictly `> PowerOn` fog density (`0.028f > 0.014f`).
  - `StalkerEyeEmissiveMultiplier`: `Blackout (4.2f) > PowerOff (2.6f) > PowerOn (1.9f)`.
  - `PowerOn.FloodlightIntensityScale (1.0f) > Blackout.FloodlightIntensityScale (0.22f)`.
  - `RenderSettings.ambientMode` MUST remain `AmbientMode.Trilight`.
  - `EmergencySconces` MUST remain enabled (`shadows = None`, `intensity > 0`) in `PowerOff` and boost strictly higher in `PowerOn`.
  - Photosensitive clamps (`PhotosensitiveBlackoutMinScale`, `PhotosensitiveExfilMinPulse`) MUST remain untouched.
  - `ViaScripting` MUST keep `0` steady-state volume stack updates and `0 B/frame` GC!
- Do NOT touch `DefaultVolumeProfile.asset`, `PC_Renderer.asset`, or `PC_RPAsset.asset` yet (Phase 4).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `ArenaLightingDomain.cs` — Calibrated Enclosed Bunker Profiles
Update the 4 `static readonly ArenaLightingProfileSpec` tables in `ArenaLightingDomain.cs`:

| Field | `PowerOffSpec` | `PowerOnSpec` | `BlackoutSpec` | `ExfilSpec` |
|---|---|---|---|---|
| `moonlightIntensity` | `0.10f` | `0.14f` | `0.06f` | `0.10f` |
| `moonlightColor` | `(0.48, 0.62, 0.84)` | `(0.58, 0.74, 0.92)` | `(0.40, 0.54, 0.78)` | `(0.48, 0.74, 0.78)` |
| `ambientIntensity` | **`0.48f`** *(was 1.10)* | **`0.68f`** *(was 0.95)* | **`0.32f`** *(was 0.95)* | **`0.46f`** *(was 0.52)* |
| `ambientColor` | `(0.042, 0.052, 0.072)` `#0B0D12` | `(0.075, 0.095, 0.125)` `#131820` | `(0.028, 0.036, 0.054)` `#07090E` | `(0.045, 0.088, 0.078)` |
| `fogDensity` | `0.022f` | `0.014f` | `0.028f` *(> PowerOn)* | `0.020f` |
| `fogColor` | `(0.024, 0.031, 0.044)` `#06080B` | `(0.038, 0.055, 0.082)` | `(0.018, 0.024, 0.036)` `#050609` | `(0.028, 0.068, 0.054)` |
| `floodlightIntensityScale` | `0.0f` | `1.0f` | `0.22f` | `0.65f` |
| `floodlightEmissiveIntensity` | `0.10f` | `2.10f` | `0.45f` | `1.75f` |
| `stalkerEyeEmissiveMultiplier` | **`2.6f`** | **`1.9f`** | **`4.2f`** *(strictly highest!)* | `2.4f` |
| `postExposure` | **`0.02f`** *(was 0.28)* | **`0.12f`** *(was 0.30)* | **`-0.08f`** *(was 0.26)* | **`-0.04f`** |
| `contrast` | `14f` | `16f` | `18f` | `18f` |
| `saturation` | `-6f` | `4f` | `-12f` | `6f` |
| `colorFilter` | `(0.95, 0.97, 1.00)` | `(0.97, 0.99, 1.00)` | `(0.88, 0.92, 1.00)` | `(0.90, 1.00, 0.94)` |
| `vignetteIntensity` | `0.28f` | `0.22f` | `0.34f` | `0.30f` |
| `vignetteSmoothness` | `0.46f` | `0.34f` | `0.48f` | `0.36f` |
| `bloomThreshold` | `1.10f` | `1.05f` | `1.05f` | `0.90f` |
| `bloomIntensity` | `0.32f` | `0.36f` | `0.42f` | `0.55f` |
| `bloomScatter` | `0.64f` | `0.65f` | `0.66f` | `0.70f` |

---

### 3.2 `CoopLightingController.cs` & `CoopS033LightingAuthoringMenu.cs` — Sky Reflection Seal & Sconce Pools
1. In `CoopS033LightingAuthoringMenu.ApplyScenePowerOffRenderSettings(Light directional)`:
   - Set `RenderSettings.skybox = null;` (prevents bright procedural daytime skybox leaks through window openings & specular reflection probes while Synty night skybox is not yet imported!).
   - Set `RenderSettings.reflectionIntensity = 0.20f;` (subtle dark concrete/metal sheen without mirror-blue sky tint!).
   - Set `RenderSettings.ambientMode = AmbientMode.Trilight;`, writing `ambientSkyColor = ambientColor`, `ambientEquatorColor = ambientColor * 0.68f`, `ambientGroundColor = ambientColor * 0.35f` (deeper floor shadow grounding!).
2. In `CoopS033LightingAuthoringMenu.ConfigureScenePlayerViewModelAndFlashlight(...)`:
   - Set `mainCam.clearFlags = CameraClearFlags.SolidColor;` and `mainCam.backgroundColor = new Color(0.024f, 0.031f, 0.044f, 1f);` (matches `PowerOff` fog seamlessly).
3. In `CoopS033LightingAuthoringMenu.BuildOrUpdateEmergencySconces()` & `BuildOrUpdateEmergencyExitSigns()`:
   - Tune `EmergencySconce` point lights from `range = 9.5f, intensity = 3.8f` -> **`range = 7.2f, intensity = 2.6f`** (`shadows = None`), keeping warm amber `#FFB35C` and HDR bulb emission `* 2.6f`. This turns sconces into distinct dramatic safety islands around doorways rather than washing the entire courtyard!
   - Tune `EmergencyExitSign` faceplate HDR red emission to `Color.white * 3.2f` and tight local red point light `range = 2.8f, intensity = 1.25f`.
4. In `CoopLightingController.cs`:
   - Sync `DefaultEmergencySconceBaseIntensity = 2.6f` (matches authored sconces cleanly).
   - Ensure `ApplyAmbientAndFog(...)` applies the exact same deeper trilight ground ratio (`0.68f` equator, `0.35f` ground) and updates `_targetCamera.backgroundColor = fogColor` whenever `_targetCamera != null && _targetCamera.clearFlags == CameraClearFlags.SolidColor` (0 B/frame GC!).
5. Execute `CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting()` via Unity Editor so `VP_S033_*.asset`, `V_AshCreek_Production.asset`, and `CZ_Arena_AshCreek.unity` are updated and saved cleanly.

---

### 3.3 `CoopViewModelCameraRig.cs` & `CoopTacticalFlashlightController.cs` — Grounded 1P Arm Lighting
Update `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs`:
1. Add calibrated constants & serialized tuning fields:
   - `public const float DefaultDarknessRimIntensity = 0.08f;` *(replaces harsh static `0.42f`!)*
   - `public const float DefaultFlashlightOpenBounceIntensity = 0.16f;`
   - `public const float DefaultFlashlightWallBounceIntensity = 0.28f;`
   - `private static readonly Color DarknessRimColor = new Color(0.62f, 0.68f, 0.78f, 1f);`
   - `private static readonly Color WarmBounceColor = new Color(0.96f, 0.90f, 0.80f, 1f);`
   - Track `_lastAppliedFillIntensity = -1f` and `_lastAppliedFillWarmth = -1f` to skip redundant native `Light` property writes when delta `< 0.002f`.
2. In `ConfigureViewModelFillLight(...)`:
   - Initialize `_viewModelFillLight.intensity = DefaultDarknessRimIntensity;` (`0.08f`), `color = DarknessRimColor`, `range = 1.8f`, `shadows = LightShadows.None`, `cullingMask = vmLayerMask`.
3. Add zero-GC public API:
   ```csharp
   public void SetFlashlightBounceContribution(float effectiveFlashlightIntensity01, float wallProximity01)
   {
       if (_viewModelFillLight == null)
           return;

       float fl = (float.IsNaN(effectiveFlashlightIntensity01) || float.IsInfinity(effectiveFlashlightIntensity01))
           ? 0f : Mathf.Clamp01(effectiveFlashlightIntensity01);
       float prox = (float.IsNaN(wallProximity01) || float.IsInfinity(wallProximity01))
           ? 0f : Mathf.Clamp01(wallProximity01);

       float activeBounce = Mathf.Lerp(_flashlightOpenBounceIntensity, _flashlightWallBounceIntensity, prox);
       float targetIntensity = Mathf.Lerp(_darknessRimIntensity, activeBounce, fl);
       float targetWarmth = fl * Mathf.Lerp(0.45f, 1.0f, prox);

       if (Mathf.Abs(targetIntensity - _lastAppliedFillIntensity) > 0.002f)
       {
           _viewModelFillLight.intensity = targetIntensity;
           _lastAppliedFillIntensity = targetIntensity;
       }
       if (Mathf.Abs(targetWarmth - _lastAppliedFillWarmth) > 0.005f)
       {
           _viewModelFillLight.color = Color.Lerp(DarknessRimColor, WarmBounceColor, targetWarmth);
           _lastAppliedFillWarmth = targetWarmth;
       }
   }
   ```
4. In `CoopTacticalFlashlightController.cs`:
   - Cache optional `private CoopViewModelCameraRig _viewModelCameraRig;` once inside `CacheOptionalDependencies()` (search `GetComponent<CoopViewModelCameraRig>()` / `GetComponentInChildren<CoopViewModelCameraRig>()`).
   - Inside `ApplyEvaluatedState(float dt)`: when `_viewModelCameraRig != null && !_isRemotePlayerRig`, call:
     `_viewModelCameraRig.SetFlashlightBounceContribution(allowLight ? Mathf.Clamp01(effectiveMultiplier) : 0f, _wallProximityBounceFactor);`
   - Strictly `0 B/frame` GC!

---

## 4. REQUIRED AUTOMATED TESTS (`P3_S06_DarkAmbientAndViewModelFill_PlayModeTests.cs`)
1. `EnclosedBunkerProfiles_DeliverDeepDarknessAndPreserveStateOrdering`: Verifies `PowerOff.AmbientIntensity <= 0.55f`, `Blackout.AmbientIntensity < PowerOff.AmbientIntensity < PowerOn.AmbientIntensity`, `PowerOff.PostExposure <= 0.05f`, and `Blackout.StalkerEyeEmissiveMultiplier > PowerOff > PowerOn`.
2. `ViewModelFillLight_GroundsArmsInDarkness_AndReflectsWarmFlashlightBounce`:
   - Flashlight OFF -> `ViewModelFillLight.intensity <= 0.10f`.
   - Flashlight ON open air (`proximity = 0.15f`) -> `intensity` rises cleanly into `[0.13f .. 0.20f]`.
   - Flashlight ON close wall (`proximity = 1.0f`) -> `intensity` rises further (`> 0.22f`) and color warms (`r > b`).
   - 60 steady-state ticks allocate `0L` GC bytes.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 3 read-only files + target write files.
2. Update `ArenaLightingDomain.cs`, `CoopLightingController.cs`, `CoopS033LightingAuthoringMenu.cs`, `CoopViewModelCameraRig.cs`, and `CoopTacticalFlashlightController.cs`.
3. Execute `CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting()` in Unity Editor and verify scene + all 5 VolumeProfiles saved cleanly.
4. Run and pass 100%: `S033`, `UrpLightingParityAuditTests`, `P3_S06`, `P3_S05`, `S034D`, `CoopDualRigIsolation`, `CoopUnifiedDualRig`, `CoopLightFeel`.
5. Deliver a concise **Sprint P3-S06 & Phase 3 Completion Report** and STOP before Phase 4.
