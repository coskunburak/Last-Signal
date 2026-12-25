---
doc_id: LS-PLAN-SCHAR05
sprint_id: S-CHAR-05
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 3 Focused Engineering Days (~16-18 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Pure C# Biomechanical Gait & Muzzle Projection)"
target_gate: G3
traceability: [REQ-GUN-001, REQ-VIS-001, REQ-UI-001, REQ-PERF-003, ADR-002, ADR-008, ADR-012]
---

# `S-CHAR-05` — Physical Gait Weapon Sway, Step-Driven Cadence & Muzzle-Projected Dynamic Crosshair

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-CHAR-01` (1P ViewModel Rig & `WeaponSocketAuthoring`), `S-CHAR-02` (`ProceduralSpringDomain` & `CoopProceduralViewModelAnimator`), `S-CHAR-03` (3P Rig), `S-CHAR-04` (4P Anim Sync).

---

## 1. EXECUTIVE SPRINT MISSION & DESIGN PHILOSOPHY

### 1.1 The Problem
Standard arcade FPS games pin the crosshair rigidly to `(Screen.width * 0.5f, Screen.height * 0.5f)` and apply only a superficial sine wave to the weapon mesh. While functional, this creates a "floating camera on rails" sensation where walking, strafing, and turning feel weightless and disconnected from the physical firearm.

### 1.2 The Production Solution (Tactical Realism Meets Co-op Kiting Readability)
Inspired by **Insurgency: Sandstorm**, **Ready or Not**, **Arma 3 (Aiming Deadzone)**, and **Escape from Tarkov (Point Shooting)**—carefully tuned for fast-paced 4-player zombie kiting—`S-CHAR-05` introduces a **Physically Coupled Gait & Muzzle-Projection System**:

1. **Biomechanical Stride / Gait Cycle (`GaitCadenceDomain`):**
   - Instead of a generic timer-based sine wave, weapon and subtle camera motion are driven by **actual distance traveled (`stridePhase` in radians)** synchronized to left-foot and right-foot heel-strike events.
   - Each footstep injects a crisp downward heel-strike impulse into the weapon's `SpringDamper3D` and fires a deterministic `OnFootstepStrike(FootSide, NormalizedSpeed)` event (hookable to footstep audio and subtle camera micro-roll).
   - Walking forward, backpedaling, strafing left/right, crouching, and sprinting each produce distinct, physically believable inertia signatures (e.g., strafing tilts the weapon barrel into the turn; stopping abruptly causes the weapon mass to carry forward slightly before settling).

2. **Free-Aim Inertia & Muzzle-Projected Physical Crosshair:**
   - The weapon has **rotational and translational inertia** during walking, turning, and recoil.
   - The HUD crosshair is **no longer nailed to screen center** during hip-fire. Instead, a zero-GC `MuzzleAimProjection` raycast (`Physics.RaycastNonAlloc` from `WeaponSocketAuthoring.Muzzle` along the physical barrel forward axis) projects the **true 3D barrel impact point** into 2D screen space (`Camera.WorldToScreenPoint`).
   - **Kiting-Safe Deadzone Clamp:** To keep rapid 180° zombie kiting responsive and prevent motion sickness, the physical crosshair's drift is clamped smoothly within a configurable circular deadzone radius around screen center (e.g., `±36–48 px` at 1080p, resolution-independent normalized screen units).
   - **Dynamic Spread / Bloom + Physical Drift:** As the player walks, sprints, jumps, or fires, the crosshair BOTH **physically sways with the barrel** AND **expands its 4 reticles** to reflect real-time dispersion.
   - **ADS Convergence:** Transitioning to ADS (`Right Click`) smoothly collapses the deadzone offset to `(0, 0)` and fades out the hip-fire crosshair as the iron sights (`AdsPivot`) align with the camera optical axis.

3. **Ballistic Honesty (Optional Configurable Coupling):**
   - Hip-fire shot origin/direction can optionally blend (`0.0 = Center-Ray`, `1.0 = True Muzzle-Ray`, default `0.75–1.0` within deadzone) so bullets land **exactly where the swaying physical crosshair is pointing**, rewarding players who time their shots between steps or drop into ADS.

4. **Accessibility & Motion-Sickness Guardrails (`REQ-UI-001`):**
   - Full support for two independent user settings:
     - `Reduced Camera Shake / Motion`: Scales camera head-bob and landing impulses down to `0%–20%` while preserving readable weapon feedback.
     - `Static Center Crosshair` toggle: Allows motion-sensitive players to lock the crosshair to screen center while retaining dynamic spread and physical weapon sway.

---

## 2. TECHNICAL ARCHITECTURE & MATHEMATICAL MODEL

### 2.1 Pure C# Domain Layer (`LastSignal.CoopZombies.Domain`)
All deterministic biomechanics, stride phase integration, inertia math, and deadzone clamping live in Pure C# (`"noEngineReferences": true`, `"references": []`) so they are 100% unit-testable via `.NET 9 CzDomainVerify` and locale-invariant (`CultureInfo.InvariantCulture`).

#### A. Stride Phase & Heel-Strike Math (`GaitCadenceState`)
Given horizontal speed $v_h$ (`m/s`), grounded state $g \in \{0, 1\}$, and `dt` clamped to $[0, 0.05]$:
- **Stride Length ($L_s$):** Interpolated by locomotion state (e.g., Crouch $= 1.15\text{ m}$, Walk $= 1.65\text{ m}$, Sprint $= 2.35\text{ m}$).
- **Phase Advance:**
  $$\Delta \phi = \frac{v_h \cdot \Delta t}{L_s} \cdot 2\pi$$
- **Heel-Strike Detection:**
  - Crossing $\phi = \pi/2$ triggers **Left Foot Strike** (`FootSide.Left`).
  - Crossing $\phi = 3\pi/2$ triggers **Right Foot Strike** (`FootSide.Right`).
- **Figure-8 Lissajous Weapon Bob:**
  - Horizontal sway (1x frequency): $x(\phi) = \sin(\phi) \cdot A_x \cdot s$
  - Vertical dip (2x frequency — dips on *both* left and right steps): $y(\phi) = -\lvert \cos(\phi) \rvert \cdot A_y \cdot s$
  - Barrel Roll (1x frequency, phase-shifted): $r_z(\phi) = \cos(\phi) \cdot A_{\text{roll}} \cdot s$
  - Where $s = \text{clamp}(v_h / v_{\text{walk}}, 0, 1.5)$ is the normalized locomotion intensity.

#### B. Free-Aim & Strafe Inertia (`WeaponInertiaState`)
- **Look Lag:** Mouse look delta $(\Delta \text{yaw}, \Delta \text{pitch})$ feeds an under-damped `SpringDamper3D` that lags the weapon barrel slightly behind rapid turns, creating palpable mass.
- **Stop/Start Momentum:** Horizontal acceleration $\vec{a}_h = (\vec{v}_t - \vec{v}_{t-1}) / \Delta t$ injects a subtle Z-axis push/pull and pitch nod when starting to walk or halting abruptly.
- **Strafe Bank:** Lateral velocity $v_{\text{strafe}}$ banks the weapon roll smoothly ($\pm 2.5^\circ$–$4.5^\circ$).

#### C. Muzzle-Projected Crosshair Deadzone Clamp (`CrosshairProjectionMath`)
Given raw projected screen offset $\vec{d}_{\text{raw}} = (p_x - c_x, p_y - c_y)$ in normalized viewport units ($[-0.5, 0.5]$):
- Apply soft radial saturation (smooth hyperbolic tangent / soft-knee clamp) so the crosshair never hits a harsh invisible wall:
  $$\vec{d}_{\text{clamped}} = \hat{d} \cdot R_{\max} \cdot \tanh\left(\frac{\|\vec{d}_{\text{raw}}\|}{R_{\max}}\right)$$
- Scale by $(1 - \text{adsAlpha})$ so ADS cleanly converges the aim point to $(0, 0)$.

---

## 3. FILE OWNERSHIP & AUTHORITATIVE C# CONTRACTS

Limit mutations strictly to these surfaces:

| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `GaitCadenceDomain.cs`, `CrosshairProjectionDomain.cs` | Create | `"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopGaitCadenceDriver.cs`, `CoopPhysicalCrosshairController.cs`, `CoopProceduralViewModelAnimator.cs` (extend), `ViewModelMotionProfile.cs` (extend), `CoopFirstPersonCameraBob.cs` | Create / Extend | Zero `UnityEngine.Input.`, `0 B/frame` GC, `Physics.RaycastNonAlloc`, `#if LS_HAS_NGO` isolated |
| **UI / HUD (`Assets/LastSignal/`)** | Existing `CoopZombiesHud` crosshair RectTransform / controller | Extend | Drive `anchoredPosition` + 4-reticle spread with `0 B/frame` GC |
| **Config Assets (`Assets/LastSignal/Config/Weapons/`)** | `VMP_M9_Tact9mm.asset`, `VMP_M870_Pump.asset` (update/create) | Tune | Distinct pistol (nimble) vs. shotgun (heavy) inertia & stride profiles |
| **Tests (`Tools/CzDomainVerify/` & `LastSignal.CoopZombies.Tests`)** | `GaitCadenceDomainTests.cs`, `CrosshairProjectionDomainTests.cs`, `CoopPhysicalCrosshairPlayModeTests.cs` | Create / Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

### Authoritative Contracts
```csharp
// Namespace: LastSignal.CoopZombies.Domain (NO UnityEngine references)
public enum FootSide : byte { Left = 0, Right = 1 }

public struct GaitStepOutput
{
    public Float3 WeaponPosOffset;
    public Float3 WeaponRotOffsetDeg;
    public Float3 CameraRotOffsetDeg;
    public float CameraVerticalOffset;
    public bool TriggeredFootstep;
    public FootSide LastFootSide;
    public float NormalizedSpreadContribution;
}

public struct GaitCadenceSolver
{
    public float StridePhaseRad;
    public GaitStepOutput Step(
        float horizontalSpeed,
        float strafeSpeed,
        float forwardAccel,
        bool isGrounded,
        bool isCrouching,
        bool isSprinting,
        float adsAlpha,
        float dt);
    public void Reset();
}

public struct CrosshairProjectionResult
{
    public float NormalizedOffsetX;   // Clamped within [-MaxRadius, +MaxRadius]
    public float NormalizedOffsetY;
    public float DynamicSpreadPixels; // Total reticle expansion
    public float CrosshairAlpha;      // Fades to 0 during ADS
}

// Namespace: LastSignal.CoopZombies.Runtime
public sealed class CoopPhysicalCrosshairController : MonoBehaviour
{
    public Vector3 CurrentAimWorldPoint { get; }
    public Vector2 CurrentScreenOffsetNormalized { get; }
    public void SetWeaponMuzzle(Transform muzzleTransform, ViewModelMotionProfile profile);
    public void SetStaticCenterMode(bool staticCenter);
}
```

---

## 4. GRANULAR WORK PACKAGES (`WP-01` – `WP-07`)

### `WP-01` — Pure C# Biomechanical Gait & Heel-Strike Solver (`GaitCadenceDomain.cs`)
- Implement `GaitCadenceSolver` in `LastSignal.CoopZombies.Domain` (100% engine-free, `dt` clamped to `[0, 0.05]`).
- Drive stride phase strictly from real horizontal displacement (`horizontalSpeed * dt / strideLength`).
- Detect exact left/right heel-strike crossings and output figure-8 weapon translation, weapon roll/pitch, subtle camera head-bob/roll, and walk/sprint spread contribution.
- Implement `CrosshairProjectionDomain.cs` with soft-knee `tanh` deadzone clamping, ADS convergence, and dynamic spread calculation.

### `WP-02` — Integrate Gait Cadence & Momentum Inertia into `CoopProceduralViewModelAnimator`
- Extend `ViewModelMotionProfile.cs` with dedicated physical gait & inertia fields:
  - `StrideLengthWalk`, `StrideLengthSprint`, `StrideLengthCrouch`
  - `HeelStrikeImpulsePos`, `HeelStrikeImpulseRot`
  - `StrafeBankDegrees`, `StopMomentumZ`, `LookLagMultiplier`
  - `CrosshairDeadzoneRadiusNorm` (e.g., `0.042f` for pistol, `0.055f` for shotgun), `CrosshairSmoothHz`
- Upgrade `CoopProceduralViewModelAnimator.cs` to feed `GaitCadenceSolver` outputs and heel-strike impulses directly into the existing `SpringDamper3D` position/rotation springs so every step has crisp, tactile weight.
- Calibrate `VMP_M9_Tact9mm.asset` (agile, tight deadzone) and `VMP_M870_Pump.asset` (heavier mass, deeper heel-strike nod, wider inertia).

### `WP-03` — Subtle Step-Driven Camera Cadence (`CoopFirstPersonCameraBob.cs`)
- Add a lightweight, zero-GC camera-rig micro-bob component driven by the exact same `GaitStepOutput` (vertical dip `~1.5–3.0 cm` on walk, subtle `±0.35°–0.65°` horizon roll synchronized to left/right footsteps, and crisp landing dip).
- Strictly respect `Reduced Camera Shake / Motion` accessibility preference (smoothly scales camera bob to `0` when enabled without affecting weapon animation or gameplay).
- Ensure the camera bob applies to a dedicated child pivot so it NEVER corrupts player yaw/pitch input or NGO transform sync.

### `WP-04` — Zero-GC Muzzle-Projected Physical Crosshair (`CoopPhysicalCrosshairController.cs`)
- Cast a single pre-allocated `Physics.RaycastNonAlloc` (`RaycastHit[1]`) per frame from `WeaponSocketAuthoring.Muzzle.position` along `Muzzle.forward` (max distance `45m`, cached `LayerMask` = `Environment | ZombieHitbox`). Fallback to `Muzzle.position + Muzzle.forward * 25f` if no hit.
- Project the 3D aim point via the **Main Camera** (`WorldToViewportPoint`), compute offset from `(0.5f, 0.5f)`, pass through `CrosshairProjectionDomain` soft-knee deadzone clamp, and smooth via `SpringDamperFloat` (`CrosshairSmoothHz`).
- Drive the HUD crosshair `RectTransform.anchoredPosition` and 4-reticle dynamic spread (`Top/Bottom/Left/Right` bars) with **`0 B/frame` GC**.
- Smoothly collapse offset to `(0, 0)` and fade alpha to `0` as `adsAlpha -> 1.0`.

### `WP-05` — Ballistic Aim Alignment & Accessibility Toggle
- Expose `CoopPhysicalCrosshairController.CurrentAimWorldPoint` to the local weapon firing bridge so hip-fire shots align cleanly with the swaying physical crosshair (configurable `MuzzleAimWeight` in `ViewModelMotionProfile`, default `0.85f` within deadzone, `1.0f` in ADS).
- Wire the `Static Center Crosshair` accessibility option (`SetStaticCenterMode(bool)`) so players who prefer a fixed center crosshair can toggle it seamlessly at runtime.

### `WP-06` — Footstep Audio/Telemetry Hook & Teardown Safety
- Expose a zero-alloc C# event `event Action<FootSide, float> OnFootstepStrike` on `CoopGaitCadenceDriver` so footstep SFX (existing or upcoming audio sprint) stays 100% phase-locked to the visual weapon/camera bob.
- Ensure all event subscriptions, cached transforms, and raycast buffers clean up safely in `OnDisable()` / `OnNetworkDespawn()`.

### `WP-07` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits
- Author `GaitCadenceDomainTests.cs` & `CrosshairProjectionDomainTests.cs` under `Tools/CzDomainVerify/` validating:
  - Zero phase advance when stationary (`horizontalSpeed == 0`)
  - Exact alternating `Left` / `Right` heel-strike triggers per stride length
  - Soft-knee `tanh` deadzone clamp never exceeds `MaxRadius` even for extreme inputs
  - ADS convergence forces offset to `(0, 0)` and `CrosshairAlpha == 0`
  - Zero NaN/Infinity across `dt` spikes
- Author `CoopPhysicalCrosshairPlayModeTests.cs` validating:
  - Crosshair `anchoredPosition` physically displaces when muzzle rotates/sways
  - `StaticCenterMode(true)` locks `anchoredPosition` to `(0, 0)`
  - Steady-state `LateUpdate()` allocates **`0 B/frame` GC** (`GC.GetTotalAllocatedBytes`)
- Run all Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).

---

## 5. PERFORMANCE, VERIFICATION & ACCEPTANCE MATRIX

| Verification Bucket | Requirement | Target / Pass Criterion |
|---|---|---|
| **Bucket A (CLI)** | `cz-s001`, `cz-s002`, `.NET 9 CzDomainVerify` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0 Failed` |
| **Bucket B (Unity PlayMode)** | `CoopPhysicalCrosshairPlayModeTests.cs` | `0` errors, `0 B/frame` GC in `Update()`/`LateUpdate()` |
| **Bucket B (Visual Feel)** | Walk / Sprint / Strafe / Turn / ADS / Fire | Distinct weight per step; crosshair physically drifts within deadzone; ADS locks cleanly to center; M870 feels heavier than M9 |
| **Bucket B (Accessibility)** | `Reduced Camera Shake` & `Static Center Crosshair` | Camera bob disables cleanly; crosshair locks to center on toggle |
| **Bucket C (MPPM 4P)** | Network bandwidth & remote parity | `0` extra network bytes (`<= 80 KB/s` preserved); remote clients unaffected |