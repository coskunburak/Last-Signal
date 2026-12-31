# Antigravity Token-Efficient Context Index — Last Signal Lighting & Flashlight Pipeline

> **Purpose:** Attach ONLY the files listed for your active sprint when prompting Antigravity. Do NOT attach the entire `Assets/LastSignal` folder. This keeps every sprint session lean (~8K–20K input tokens), razor-sharp, and free of cross-system regressions.

---

## 1. Quick-Reference Codebase Map (Lighting & Flashlight Vertical Slice Only)

### A. Domain Layer (Pure C#, Zero UnityEngine Dependencies)
| File Path | Role & Key Symbols |
|---|---|
| `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDomain.cs` | `TacticalFlashlightDomain`, `FlashlightOutputState`, `FlashlightFaultKind`, `ArenaFogMood`, `ArenaFogProfileSpec`. Holds `HipSpotAngleDegrees = 60f`, `AdsSpotAngleDegrees = 42f`, `HipRangeMeters = 30f`, `AdsRangeMeters = 36f`. |
| `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalLightFeelDomain.cs` | `MuzzleStrobeConfig`, `MuzzleStrobeState`, `FlashlightFlickerState` (hit flicker 0.22s & low-HP micro-flicker). |
| `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs` | `ArenaLightingState` (`PowerOff`, `PowerOn`, `Blackout`, `Exfil`), `LightingQualityPreset` (`Low`, `Medium`, `High`), `ArenaLightingProfileSpec`, `FlashlightQualitySpec`, photosensitive clamps. |
| `Assets/LastSignal/Scripts/CoopZombies/Domain/DualRigVisibilityDomain.cs` | `DualRigPresentationMode`, `DualRigVisibilityPlan`, `FlashlightSocketSource` (`None`, `FirstPersonMuzzle`, `ThirdPersonWeaponMuzzle`). |

### B. Runtime Layer (MonoBehaviours, Shaders, Materials)
| File Path | Role & Key Symbols |
|---|---|
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` | Local player primary flashlight presenter: `SpotLight`, `CoopFlashlightCookieFactory` cookie, `VolumetricAdditionalLight`, procedural cone mesh, angular lag, ADS focus, fault dips, toggle input. |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` | Enforces 1 active SpotLight per player, switches between `FpFlashlightSocket` (FP_ViewModel layer) and `TpFlashlightSocket` (Default layer), ensures `FpVolumetricCone` & `TpVolumetricCone` never activate simultaneously. |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightCookieFactory.cs` | Procedural radial LED spotlight cookie generator (`CookieResolution`, `EvaluateRadialIntensity`, `CreateTacticalCookie`). |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightFlickerController.cs` | Owner-scoped damage & low-HP flicker driver forwarding `_externalFlickerMultiplier` to `CoopTacticalFlashlightController`. |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` | Scene lighting state machine: `ViaScripting` URP Volumes, `RenderSettings` trilight ambient, directional moonlight, facility floodlights, emergency sconces, Stalker eyes, 4-player flashlight registry. |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVolumetricAtmosphereDirector.cs` | Caches `VolumetricFogVolumeComponent` (`com.cqf.urpvolumetricfog.runtime`), drives mood transitions & quality tiers (0/1/2). |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs` | URP Layer 29 Overlay Camera (`ViewModelCamera`) + `ViewModelFillLight` (`intensity = 0.42f` cool blue-white currently). |
| `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigVisibilityController.cs` | Master FP/TP visibility state machine (`LocalFirstPerson`, `LocalThirdPersonDebug`, `RemoteThirdPerson`, `DeadOrSpectating`). |
| `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` | Custom URP transparent volumetric cone shader (`"LastSignal/FlashlightCone"`). Currently additive without depth intersection or 1P axial fade. |
| `Assets/LastSignal/Materials/M_FlashlightVolumetricBeam.mat` & `M_FlashlightVolumetricCone.mat` | Shared volumetric beam materials driven by `LastSignal/FlashlightCone`. |

### C. Editor Authoring & URP Settings
| File Path | Role & Key Symbols |
|---|---|
| `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` | Menu `16. Build S033 Night & Blackout Lighting Profiles & Validate`: generates `VP_S033_*`, `V_AshCreek_Production`, emergency sconces, exit signs, flashlight cone materials, and wires `CZ_Arena_AshCreek.unity`. |
| `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` | Menu `1. Build Playable Low-Poly Arena (Ash Creek)`: builds `CZ_Arena_AshCreek.unity` slabs, walls, windows, NavMesh, stations, and player spawn. |
| `Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset` | URP Pipeline Asset (HDR, Depth/Opaque Texture, 2048px Additional Lights Shadow/Cookie Atlas, SoftShadowsQuality=3). |
| `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset` | URP Forward+ (`m_RenderingMode: 2`) Renderer with `ScreenSpaceAmbientOcclusion`, `DecalRendererFeature`, `VolumetricFogRendererFeature`. |
| `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset` | Global fallback VolumeProfile (contains orphaned Unity test components to clean up). |
| `Assets/LastSignal/Settings/Rendering/LightingProfiles/V_AshCreek_Production.asset` & `VP_S033_*.asset` | State-specific URP VolumeProfiles (`PowerOff`, `PowerOn`, `Blackout`, `Exfil`). |

### D. Automated Regression Tests (Verification Gates)
| Test File | Key Invariants Checked |
|---|---|
| `Assets/LastSignal/Scripts/Tests/CoopZombies/S034D_Volumetric_Flashlight_DomainTests.cs` | Debounce, ADS angle/range/intensity, fault curves, accessibility `>= 0.85f`, exact fog profile specs. |
| `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs` | SpotLight soft shadows, cookie resolution/clamp/bilinear, `VolumetricAdditionalLight`, angle/range bounds, `0 B/frame GC`, `OnDestroy` cookie cleanup. |
| `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDualRigIsolationPlayModeTests.cs` | Distinct FP/TP layers, Overlay Camera stack, `IsFpConeActive != IsTpConeActive`, `ActiveSpotLightCount == 1`, `0 B/frame GC`. |
| `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopUnifiedDualRigPlayModeTests.cs` | `CountActiveSpotLights(root) <= 1`, F5 toggle isolation, `0 B/frame GC`. |
| `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopLightFeelPlayModeTests.cs` | Damage flicker click + intensity dip/recovery, remote isolation, `0 B/frame GC`. |
| `Assets/LastSignal/Scripts/Tests/CoopZombies/S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests.cs` | MatchPhase lighting resolution, photosensitive clamps, Stalker eye contrast, 4-player flashlight cross-quality spec. |
| `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/UrpLightingParityAuditTests.cs` | `ViaScripting` 0 steady-state polls, 4-state smooth transition, MPB no material cloning, 4-player flashlights across Low/Med/High, Emergency Sconces, ACES+Bloom+Vignette in VolumeProfiles, `0 B/frame GC`. |
| `Assets/LastSignal/Scripts/Tests/CoopZombies/S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs` | 6 zones, 22 windows, 8 doors, `>= 4.5m` corridors, `>= 14m` kiting ring, 0 dead ends, BalanceCatalog SHA-256 checksum. |

---

## 2. Per-Sprint Minimal Context Attachment Table (Copy-Paste into Antigravity)

| Sprint | Attach ONLY These Files to Antigravity Context | Max Files |
|---|---|---|
| **P1-S01** | `CoopFlashlightCookieFactory.cs`, `CoopTacticalFlashlightController.cs`, `CoopDualRigFlashlightRouter.cs`, `S034D_Volumetric_Flashlight_PlayModeTests.cs`, `CoopUnifiedDualRigPlayModeTests.cs` | 5 |
| **P1-S02** | `CoopTacticalFlashlightController.cs`, `CoopDualRigFlashlightRouter.cs`, `TacticalFlashlightDomain.cs`, `S034D_Volumetric_Flashlight_PlayModeTests.cs`, `CoopDualRigIsolationPlayModeTests.cs` | 5 |
| **P2-S03** | `LastSignal_FlashlightCone.shader`, `M_FlashlightVolumetricBeam.mat`, `M_FlashlightVolumetricCone.mat`, `CoopDualRigFlashlightRouter.cs`, `CoopTacticalFlashlightController.cs`, `CoopS033LightingAuthoringMenu.cs` | 6 |
| **P2-S04** | `CoopTacticalFlashlightController.cs`, `CoopDualRigFlashlightRouter.cs`, `LastSignal_FlashlightCone.shader`, `T_VfxSoftDust.png.meta` (reference path), `S034D_Volumetric_Flashlight_PlayModeTests.cs`, `CoopDualRigIsolationPlayModeTests.cs` | 6 |
| **P3-S05** | `CoopZombiesArenaAuthoringMenu.cs`, `CoopS033LightingAuthoringMenu.cs`, `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs`, `ArenaLightingDomain.cs` | 4 |
| **P3-S06** | `ArenaLightingDomain.cs`, `CoopLightingController.cs`, `CoopS033LightingAuthoringMenu.cs`, `CoopViewModelCameraRig.cs`, `CoopViewModelCameraSetup.cs`, `S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests.cs`, `UrpLightingParityAuditTests.cs` | 7 |
| **P4-S07** | `DefaultVolumeProfile.asset`, `V_AshCreek_Production.asset`, `VP_S033_PowerOff.asset`, `CoopS033LightingAuthoringMenu.cs`, `CoopLightingController.cs`, `RenderPipelineAdapter.cs`, `UrpLightingParityAuditTests.cs` | 7 |
| **P4-S08** | `PC_Renderer.asset`, `PC_RPAsset.asset`, `CoopTacticalFlashlightController.cs`, `CoopVolumetricAtmosphereDirector.cs`, `CoopLightingController.cs`, `ArenaLightingDomain.cs`, `UrpLightingParityAuditTests.cs` | 7 |
| **P5-S09** | `CoopZombiesArenaAuthoringMenu.cs`, `CoopS033LightingAuthoringMenu.cs`, `CoopPolygonThemeCatalog.asset`, `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs`, `CoopBunkerCeilingAuthoringUtility.cs` *(created in P3-S05)* | 5 |
| **P5-S10** | `CoopTacticalFlashlightController.cs`, `CoopDualRigFlashlightRouter.cs`, `CoopLightingController.cs`, `CoopVolumetricAtmosphereDirector.cs`, `CoopViewModelCameraRig.cs`, `LastSignal_FlashlightCone.shader`, `S034D_Volumetric_Flashlight_PlayModeTests.cs`, `UrpLightingParityAuditTests.cs` | 8 |

---

## 3. Exact `CZ_Arena_AshCreek.unity` Spatial Coordinates (Avoids Loading 10MB Scene YAML!)

Never feed `CZ_Arena_AshCreek.unity` raw YAML to Antigravity. Use these exact verified bounds extracted from `CoopZombiesArenaAuthoringMenu.cs`:

- **Base Ground (`Ground_Base`):** center `(8, -0.25, 6)`, size `(92, 0.5, 92)`
- **Zone 0 — Courtyard (`Slab_Courtyard`):** center `(0, 0.01, -2)`, size `(34, 0.04, 26)` -> **X: `[-17.0 .. +17.0]`**, **Z: `[-15.0 .. +11.0]`**
- **Zone 1 — North Signal Yard (`Slab_NorthSignalYard`):** center `(0, 0.01, 22)`, size `(34, 0.04, 20)` -> **X: `[-17.0 .. +17.0]`**, **Z: `[+12.0 .. +32.0]`**
- **Zone 2 — East Armory (`Slab_EastArmory`):** center `(27, 0.01, 1)`, size `(18, 0.04, 24)` -> **X: `[+18.0 .. +36.0]`**, **Z: `[-11.0 .. +13.0]`**
- **Perimeter Walls:** Height `4.0m` (`center.y = 2.0m`, bottom `0.0m`, top `4.0m`). Thickness `1.0m`.
  - South Courtyard Wall: `z = -15.5`, X `[-18 .. +18]` (windows at `x = -8, +8`)
  - West Courtyard/North Wall: `x = -17.5`, Z `[-16 .. +33]` (windows at `z = -6, +4`)
  - North Yard Top Wall: `z = +32.5`, X `[-18 .. +18]` (windows at `x = -8, +8`)
  - North Yard East Wall: `x = +17.5`, Z `[+12 .. +32]`
  - East Armory North Wall: `z = +13.5`, X `[+18 .. +36]`
  - East Armory South Wall: `z = -11.5`, X `[+18 .. +36]`
  - East Armory Far Wall: `x = +36.5`, Z `[-12 .. +14]` (windows at `z = -4, +6`)
  - Dividers: North Divider at `z = +11.5` (opening centered at `x = 0`, width `6m`), East Divider at `x = +17.5` (opening at `z = 0..5.5`).
- **Window Openings:** Sill `0.0..0.45m`, Opening `0.45..2.40m`, Lintel `2.40..4.00m`.
- **Emergency Sconces:** Mounted at `Y = 2.35m`; **Emergency Exit Signs:** Mounted at `Y = 2.95m`.
- **Safe Ceiling Clearance:** Roof slab underside at **`Y = 4.05m`**, structural ceiling ribs bottom edge at **`Y >= 3.65m`** (well above 2.95m exit signs, 2.4m window lintels, and 2.0m NavMesh/player clearance!).
