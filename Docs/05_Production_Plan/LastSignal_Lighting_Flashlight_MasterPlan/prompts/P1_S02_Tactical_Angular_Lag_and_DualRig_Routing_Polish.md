# MASTER SPRINT PROMPT — P1-S02: Weapon-Mounted Angular Spring Lag, Micro-Sway & Dual-Rig Socket Polish

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Gameplay & Camera-Feel Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

Your mission in **Sprint P1-S02** is to eliminate the "robotic headlamp welded to the crosshair" feel of the flashlight during live gameplay when `CoopDualRigFlashlightRouter` is active—restoring tactile weapon-mounted angular spring inertia, extreme-flick deviation clamping, ADS tightening, subtle breathing/walk micro-sway, recoil micro-kick, and silky-smooth remote Co-op beam interpolation at **`0 B/frame` steady-state GC**.

### Verified Codebase Root Cause (Direct Audit)
1. In `CoopTacticalFlashlightController.UpdateRigPose(float dt)` (lines ~318–324), whenever `_externalSocketTransform != null`, the method short-circuits and executes `_lightTransform.SetPositionAndRotation(_externalSocketTransform.position, _externalSocketTransform.rotation); return;`, **completely bypassing** `Quaternion.Slerp` lag!
2. Furthermore, `CoopDualRigFlashlightRouter.TickRouterImmediate()` runs at `[DefaultExecutionOrder(76)]` and ALSO overwrites `_spotLight.transform.SetPositionAndRotation(activeSocket.position, activeSocket.rotation)` directly every frame!
3. Because `CoopDualRigVisibilityController` routes the live player through `CoopDualRigFlashlightRouter`, the smooth angular lag verified in standalone `S034D` PlayMode tests is **never experienced by the player in `CZ_Arena_AshCreek`**!

### Architectural Solution (Single-Authority Pose Ownership)
1. Extract pure, deterministic, Unity-free flashlight dynamics math into **`TacticalFlashlightDynamicsDomain.cs`** (lag rates, max deviation clamp, frame-rate-independent Slerp alpha, idle/walk sway, recoil kick + decay, accessibility clamping).
2. Make **`CoopTacticalFlashlightController`** the **single authority** for smoothed world rotation (both standalone and when routed via `_externalSocketTransform`), while **`CoopDualRigFlashlightRouter`** hands off pose evaluation cleanly via a frame-deduplicated `SyncRoutedPoseIfNeeded(Transform activeSocket, float dt)` call (preserving direct snap fallback when `_tacticalFlashlight == null` for standalone router unit tests!).
3. Snap rotation instantaneously on `FirstPersonMuzzle <-> ThirdPersonWeaponMuzzle` socket switches (`F5`/`V`) so toggling camera views never causes the beam to sweep wildly across the screen.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 4 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDomain.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDualRigIsolationPlayModeTests.cs`
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopUnifiedDualRigPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDynamicsDomain.cs` *(CREATE — pure C# deterministic dynamics solver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` *(MODIFY)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/P1_S02_FlashlightDynamics_DomainTests.cs` *(CREATE)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P1_S02_FlashlightDynamics_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT touch `TacticalFlashlightDomain.cs` (keep S034D constants immutable).
- Do NOT touch `LastSignal_FlashlightCone.shader` or any `.mat` files (Phase 2).
- Do NOT touch `ArenaLightingDomain.cs`, `CoopLightingController.cs`, `CoopPlayerController.cs`, or `CZ_Arena_AshCreek.unity`.

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `TacticalFlashlightDynamicsDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalFlashlightDynamicsDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

```csharp
public readonly struct FlashlightSwayAngles
{
    public readonly float PitchDegrees;
    public readonly float YawDegrees;
    public FlashlightSwayAngles(float pitchDegrees, float yawDegrees)
    {
        PitchDegrees = pitchDegrees;
        YawDegrees = yawDegrees;
    }
}
```

Implement `public struct TacticalFlashlightDynamicsState` with constants:
- `public const float HipLagRate = 14.5f;` *(tactile, weighted trailing behind crisp mouse flicks)*
- `public const float AdsLagRate = 26.0f;` *(snappy sight-picture lock in ADS)*
- `public const float RemoteLagRate = 18.0f;` *(smooth interpolation over <= 30 Hz remote Netcode updates)*
- `public const float HipMaxDeviationDegrees = 6.5f;` *(caps extreme 180° flick lag so beam never clips sideways through body/barrel)*
- `public const float AdsMaxDeviationDegrees = 2.2f;`
- `public const float RemoteMaxDeviationDegrees = 12.0f;`
- `public const float RecoilDecayRate = 22.0f;`
- `public const float MaxRecoilPitchDegrees = 2.2f;`
- `public const float MaxRecoilYawDegrees = 0.85f;`
- `public const float MaxStepSeconds = 0.05f;`
- `public const float PhaseWrapPeriodSeconds = 2048.0f;`

Methods:
1. `public void Reset()` — resets `_phaseSeconds = 0f`, `_recoilPitchDeg = 0f`, `_recoilYawDeg = 0f`.
2. `public void TriggerRecoilKick(float pitchKickDegrees, float yawKickDegrees, bool reducedMotion)`:
   - Sanitizes NaN/Infinity to `0f`.
   - Scales by `reducedMotion ? 0.25f : 1.0f`.
   - Accumulates into `_recoilPitchDeg` (clamped `[-MaxRecoilPitchDegrees, MaxRecoilPitchDegrees]`; negative pitch = upward muzzle kick in Unity local X-Euler) and `_recoilYawDeg` (clamped `[-MaxRecoilYawDegrees, MaxRecoilYawDegrees]`).
3. `public static float ResolveEffectiveLagRate(float adsAmount01, bool isRemotePlayer)`:
   - Returns `RemoteLagRate` if `isRemotePlayer`, else `Lerp(HipLagRate, AdsLagRate, Clamp01(adsAmount01))`.
4. `public static float ResolveMaxDeviationDegrees(float adsAmount01, bool isRemotePlayer)`:
   - Returns `RemoteMaxDeviationDegrees` if `isRemotePlayer`, else `Lerp(HipMaxDeviationDegrees, AdsMaxDeviationDegrees, Clamp01(adsAmount01))`.
5. `public static float ComputeSlerpAlpha(float dt, float lagRate)`:
   - Sanitizes `dt` (if `NaN`/`Inf`/`<= 0` return `0f`; clamp max to `MaxStepSeconds`).
   - Returns `Clamp01(1f - (float)Math.Exp(-Math.Max(1f, lagRate) * clampedDt))`.
6. `public FlashlightSwayAngles StepAndEvaluateOffsets(float dt, float adsAmount01, float normalizedMoveSpeed01, bool reducedMotion)`:
   - Sanitizes `dt` (`[0, MaxStepSeconds]`), advances `_phaseSeconds = (_phaseSeconds + clampedDt) % PhaseWrapPeriodSeconds`.
   - Decays recoil exponentially: `float rDecay = (float)Math.Exp(-RecoilDecayRate * clampedDt);` and zeroes values whose `Math.Abs(...) < 0.001f`.
   - Evaluates subtle organic weapon-mount sway (strictly `0f` when `reducedMotion == true`):
     - **Idle breathing (strictly `<= 0.14°` peak):**
       `float idlePitch = 0.11f * (float)Math.Sin(_phaseSeconds * 1.35);`
       `float idleYaw   = 0.09f * (float)Math.Cos(_phaseSeconds * 0.675);`
       *(CRITICAL: Keeping idle breathing `<= 0.14°` guarantees `S034D_Volumetric_Flashlight_PlayModeTests.Controller_AngularLag_SmoothlyTracksCameraRotationAndOffset` always settles well below its `< 0.5°` assertion!)*
     - **Walk/sprint cadence (`move = Clamp01(normalizedMoveSpeed01)`):**
       `float walkPitch = 0.42f * (float)Math.Sin(_phaseSeconds * 7.4) * move;`
       `float walkYaw   = 0.55f * (float)Math.Cos(_phaseSeconds * 3.7) * move;`
     - **ADS dampening:** multiply `(idle + walk)` by `Lerp(1.0f, 0.15f, Clamp01(adsAmount01))`.
   - Return `new FlashlightSwayAngles(swayPitch + _recoilPitchDeg, swayYaw + _recoilYawDeg)`.

---

### 3.2 `CoopTacticalFlashlightController.cs` — Routed Lag, Clamping & Sway Integration
Update `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs`:

1. **Serialized Fields (`[Header("Tactical Inertia & Sway")]`):**
   - `[SerializeField] private bool _enableRoutedSocketLag = true;`
   - `[SerializeField] private bool _enableMicroSway = true;`
   - `[SerializeField, Range(0f, 1.5f)] private float _swayScale = 1.0f;`
   - `[SerializeField] private bool _isRemotePlayerRig;`
2. **Cached Runtime Fields (0 B/frame GC):**
   - `private TacticalFlashlightDynamicsState _dynamics;`
   - `private Vector3 _lastRootPosition;`
   - `private bool _hasLastRootPosition;`
   - `private float _smoothedMoveSpeed01;`
   - `private Transform _lastExternalSocket;`
   - `private int _lastPoseTickFrame = -1;`
   - `private float _lastEvaluatedAds01;`
   - `private bool _lastEvaluatedReduceMotion;`
3. **Public Control APIs:**
   - `public Quaternion CurrentSmoothedWorldRotation => _currentWorldRotation;`
   - `public void TriggerRecoilKick(float pitchKickDegrees, float yawKickDegrees = 0f)`
   - `public void ResetRotationSmoothing()` -> sets `_rotationInitialized = false;`
   - `public void SetRemotePlayerMode(bool isRemote)` -> sets `_isRemotePlayerRig = isRemote;`
   - `public void SyncRoutedPoseIfNeeded(Transform activeSocket, float dt)`:
     - Updates `_externalSocketTransform = activeSocket;`
     - If `_lastPoseTickFrame == Time.frameCount && _lastExternalSocket == activeSocket`, returns immediately (zero double-stepping when both `CoopTacticalFlashlightController.LateUpdate` and `CoopDualRigFlashlightRouter.LateUpdate` run in the same frame!).
     - Otherwise calls `UpdateRigPose(dt, _lastEvaluatedAds01, _lastEvaluatedReduceMotion)`.
4. **Refactored `UpdateRigPose(float dt, float adsAmount01, bool reducedMotion)`:**
   - Record `_lastPoseTickFrame = Time.frameCount;`
   - Estimate normalized movement speed from pure `transform.position` delta (0 extra dependencies, 0 GC):
     - If `!_hasLastRootPosition`: `_lastRootPosition = transform.position; _hasLastRootPosition = true; _smoothedMoveSpeed01 = 0f;`
     - Else if `dt > 0.0001f`:
       `float rawSpeed01 = Mathf.Clamp01((transform.position - _lastRootPosition).magnitude / (dt * 6.0f));`
       `_lastRootPosition = transform.position;`
       `_smoothedMoveSpeed01 = Mathf.Lerp(_smoothedMoveSpeed01, rawSpeed01, 1f - Mathf.Exp(-10f * Mathf.Min(dt, 0.05f)));`
   - Determine `targetWorldPos` and `targetWorldRot`:
     - If `_externalSocketTransform != null`:
       - If `_lastExternalSocket != _externalSocketTransform`: `_rotationInitialized = false; _lastExternalSocket = _externalSocketTransform;`
       - `targetWorldPos = _externalSocketTransform.position;`
       - `targetWorldRot = _externalSocketTransform.rotation;`
     - Else:
       - `_lastExternalSocket = null;`
       - `Transform aimSource = _playerCamera != null ? _playerCamera.transform : transform;`
       - `targetWorldPos = aimSource.TransformPoint(_cameraLocalOffset);`
       - `targetWorldRot = aimSource.rotation;`
   - Compute `_currentWorldRotation`:
     - If `!_rotationInitialized || dt <= 0f || (_externalSocketTransform != null && !_enableRoutedSocketLag)`:
       `_currentWorldRotation = targetWorldRot; _rotationInitialized = true;`
     - Else:
       - Use `_externalSocketTransform != null ? TacticalFlashlightDynamicsState.ResolveEffectiveLagRate(adsAmount01, _isRemotePlayerRig) : Mathf.Max(1f, _angularLagRate)` (preserves exact `_angularLagRate` curve for standalone `S034D` test!).
       - `float alpha = TacticalFlashlightDynamicsState.ComputeSlerpAlpha(dt, effectiveRate);`
       - `_currentWorldRotation = Quaternion.Slerp(_currentWorldRotation, targetWorldRot, alpha);`
       - **Extreme Flick Deviation Clamp** (applied whenever `_externalSocketTransform != null`, so `S034D`'s standalone 60° single-step test is untouched while live routed gameplay never over-lags!):
         ```csharp
         if (_externalSocketTransform != null)
         {
             float maxDev = TacticalFlashlightDynamicsState.ResolveMaxDeviationDegrees(adsAmount01, _isRemotePlayerRig);
             float currentDev = Quaternion.Angle(targetWorldRot, _currentWorldRotation);
             if (currentDev > maxDev && currentDev > 0.0001f)
             {
                 float pullT = 1f - (maxDev / currentDev);
                 _currentWorldRotation = Quaternion.Slerp(_currentWorldRotation, targetWorldRot, pullT);
             }
         }
         ```
   - Apply sway + recoil cleanly:
     - `bool applySway = _enableMicroSway && _swayScale > 0.001f && (_externalSocketTransform != null || _smoothedMoveSpeed01 > 0.01f);`
     - Evaluate `FlashlightSwayAngles angles = _dynamics.StepAndEvaluateOffsets(dt, adsAmount01, _smoothedMoveSpeed01, reducedMotion || !applySway);`
     - `Quaternion finalWorldRot = _currentWorldRotation * Quaternion.Euler(angles.PitchDegrees * _swayScale, angles.YawDegrees * _swayScale, 0f);`
     - `_lightTransform.SetPositionAndRotation(targetWorldPos, finalWorldRot);`
5. **Spatial Impulse Physical Jolt:**
   - In `HandleSpatialImpulseTriggered(SpatialImpulseKind kind, Vector3 worldOrigin)`, after triggering the existing fault dip, also call `TriggerRecoilKick(-1.4f, 0.55f);` so melee hits and boss roars physically jar the beam!

---

### 3.3 `CoopDualRigFlashlightRouter.cs` — Single-Authority Pose Handoff
Update `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs`:
1. Track `private FlashlightSocketSource _lastActiveSocketSource = FlashlightSocketSource.None;`
2. In `ApplyVisibilityPlan(in DualRigVisibilityPlan plan, bool isFlashlightEnabled)`:
   - If `_lastActiveSocketSource != plan.ActiveFlashlightSource`:
     `_tacticalFlashlight?.ResetRotationSmoothing();`
     `_lastActiveSocketSource = plan.ActiveFlashlightSource;`
   - When `_tacticalFlashlight != null`, do NOT stomp `_spotLight.transform.SetPositionAndRotation` inside `ApplyVisibilityPlan` after `SetExternalSocketRouter` unless `hasActiveEmitter` just snapped; let `TickRouterImmediate()` delegate cleanly!
3. In `TickRouterImmediate()`:
   - Replace the unconditional `_spotLight.transform.SetPositionAndRotation(activeSocket.position, activeSocket.rotation);` with:
     ```csharp
     if (_spotLight != null)
     {
         if (_spotLight.enabled != hasActiveEmitter)
             _spotLight.enabled = hasActiveEmitter;

         if (hasActiveEmitter)
         {
             if (_tacticalFlashlight != null)
                 _tacticalFlashlight.SyncRoutedPoseIfNeeded(activeSocket, Time.deltaTime);
             else
                 _spotLight.transform.SetPositionAndRotation(activeSocket.position, activeSocket.rotation);
         }
     }
     ```
   - This preserves 100% of standalone router tests (`_tacticalFlashlight == null`) while giving live gameplay silky single-authority weapon-mounted flashlight inertia!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombies/P1_S02_FlashlightDynamics_DomainTests.cs`)
1. `ResolveLagAndDeviation_TightensInAds_AndUsesRemoteBudgetForCoop`: Asserts `AdsLagRate > HipLagRate`, `AdsMaxDeviationDegrees < HipMaxDeviationDegrees`, and remote profile values.
2. `ComputeSlerpAlpha_IsFrameRateIndependent_AndSanitizesBadDt`: Verifies `1 - (1 - a16)^2 ≈ a32` within `0.001f`, and `NaN`/`Infinity`/`0`/`-1` return `0f`.
3. `RecoilKick_ClampsToMaxBounds_RespectsReducedMotion_AndDecaysToZero`: Verifies huge kick clamps to `MaxRecoilPitchDegrees` / `MaxRecoilYawDegrees`, `reducedMotion` scales to 25%, and decays to `0f` within `0.45s`.
4. `SwayEvaluation_ScalesWithMovement_DampensInAds_AndZeroesInReducedMotion`: Asserts walking sway > idle sway, ADS sway < 25% of hip sway, and `reducedMotion = true` outputs `0f`.

### 4.2 PlayMode Tests (`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P1_S02_FlashlightDynamics_PlayModeTests.cs`)
1. `RoutedExternalSocket_PreservesAngularLag_AndClampsExtreme90DegreeFlick`: Wires `CoopTacticalFlashlightController` + `CoopDualRigFlashlightRouter` with an FP socket, snaps socket yaw by `90°`, ticks `0.016f`, asserts `angleDiff > 0.5f` (lag active!) AND `angleDiff <= HipMaxDeviationDegrees + 0.5f` (clamped!), then ticks 35 frames and asserts convergence `< 0.5°`.
2. `DualRigRouter_ModeSwitch_SnapsImmediatelyWithoutSweeping`: Switches `FirstPersonMuzzle` -> `ThirdPersonWeaponMuzzle` facing `180°` opposite, verifies immediate snap (`< 1.0°`) on the switch frame.
3. `SteadyStateRoutedTick_WithLagAndSway_AllocatesZeroBytesPerFrame`: 10 warmup frames + 60 measured frames calling `TickFlashlight(0.016f)` + `TickRouterImmediate()` -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 4 files in **READ-ONLY CONTEXT** + target write files.
2. Implement `TacticalFlashlightDynamicsDomain.cs`, update `CoopTacticalFlashlightController.cs` and `CoopDualRigFlashlightRouter.cs`, and add both test files.
3. Verify **0 C# compiler errors, 0 warnings**.
4. Run and pass 100%: `S034D` Domain & PlayMode, `P1_S02` Domain & PlayMode, `P1_S01` Domain & PlayMode, `CoopDualRigIsolationPlayModeTests`, `CoopUnifiedDualRigPlayModeTests`, `CoopLightFeelPlayModeTests`.
5. Deliver a concise **Sprint P1-S02 & Phase 1 Completion Report** and STOP before Phase 2.
