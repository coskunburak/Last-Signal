---
doc_id: LS-PLAN-SFEEL01
sprint_id: S-FEEL-01
project: Project Last Signal
version: 4.0.0
date: 2026-12-14
language: en
phase: P03
days: 1-2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Pure C# Directional Physics & Haptics)"
target_gate: G3
traceability: [REQ-COMBAT-001, REQ-VIS-001, REQ-UI-001, REQ-PERF-003, ADR-002, ADR-008, ADR-012]
---

# `S-FEEL-01` — Damage Feedback Contract, Directional Camera/ViewModel Flinch, Hit-Slow & Asymmetric Haptics

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-CHAR-01`..`S-CHAR-05.1` (`HeadBobPivot`, `ProceduralSpringDomain`, `CoopProceduralViewModelAnimator`, `CoopHeadBobController`).

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Eliminate "silent/weightless zombie hits" where players drop to Downed state without physically feeling incoming attacks. `S-FEEL-01` establishes the **authoritative, zero-GC Damage Feedback Pipeline** that downstream visual (`S-FEEL-02`) and audio (`S-FEEL-03`) sprints consume, while immediately delivering:
1. **Pure C# `DamageFeedbackDomain.cs`:** Computes exact local-space hit azimuth $\theta \in (-\pi, \pi]$, classifies hit sector (`Front`, `Rear`, `Left`, `Right`), scales impulse severity by damage ratio and armor (`AP`) vs. health (`HP`) impact, and outputs deterministic camera & ViewModel spring impulses.
2. **Directional Camera Punch (`HeadBobPivot`):** Rear hits snap the player's head forward (`+Pitch` nod + `+Z` shove + slight shoulder roll); flank hits roll the camera sharply *away* from the claw impact (`6°–10°` roll + subtle yaw deflection).
3. **ViewModel Flinch (`CoopProceduralViewModelAnimator`):** Injects a synchronized counter-flinch impulse into the weapon's `SpringDamper3D` so hands and gun recoil viscerally without locking player aim or breaking ADS.
4. **Tactile Micro Hit-Slow (Anti-Stunlock Friction):** Applies a brief, smooth `0.18–0.22s` movement speed dampener (`~25%–30%` reduction with smooth exponential recovery and anti-chain-stunlock cooldown) so getting swarmed feels heavy and dangerous while always preserving counterplay/escape.
5. **Asymmetric Gamepad Haptics (New Input System):** Drives left/right motor rumble weighted by attacker azimuth (left hit -> stronger low-frequency left motor; right hit -> stronger high-frequency right motor; rear hit -> balanced heavy thud), cleanly stopping on pause/disable/disconnect.
6. **Co-op Local-Only Isolation (`#if LS_HAS_NGO`):** Guarantees only the damaged local player (`IsOwner == true` or Solo `LocalLoopback`) experiences camera punch, hit-slow, and haptics—zero cross-client bleed in 4P co-op.

---

### 2. Mathematical Model (`DamageFeedbackDomain.cs`)

All math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`).

#### 2.1 Local-Space Azimuth & Sector Classification
Given player planar forward $\vec{f} = (f_x, f_z)$, planar right $\vec{r} = (r_x, r_z)$, player position $\vec{P}$, and attacker world position $\vec{A}$:
- Let $\vec{d} = \text{Normalize}((A_x - P_x, A_z - P_z))$. (If $\|\vec{d}\| < 10^{-4}$, default to Front $(0, 1)$).
- Compute local components:
  $$d_{\text{fwd}} = \vec{d} \cdot \vec{f}, \qquad d_{\text{right}} = \vec{d} \cdot \vec{r}$$
- Signed azimuth angle in radians ($\theta = 0$ is dead-ahead, $+\pi/2$ is right, $-\pi/2$ is left, $\pm\pi$ is directly behind):
  $$\theta = \text{atan2}(d_{\text{right}}, d_{\text{fwd}})$$
- **Sector Classification:**
  - `Front`: $|\theta| \le \frac{\pi}{4}$ (`45°`)
  - `Right`: $\frac{\pi}{4} < \theta < \frac{3\pi}{4}$ (`45°..135°`)
  - `Left`: $-\frac{3\pi}{4} < \theta < -\frac{\pi}{4}$ (`-135°..-45°`)
  - `Rear`: $|\theta| \ge \frac{3\pi}{4}$ (`135°..180°`)

#### 2.2 Severity & Armor (`AP`) Attenuation
- Normalized damage severity:
  $$s = \text{Clamp}\left(\frac{\text{damageAmount}}{35.0}, 0.35, 1.35\right)$$
- Armor absorption factor: If `armorAbsorbed > 0` and `healthDamage <= 0`, multiply camera punch by `0.72` (tactical vest absorbs some whiplash while still feeling solid).
- Accessibility factor: If `reducedCameraShake == true`, multiply camera rotational/positional punch by `0.25` (directional cue preserved, zero motion sickness).

#### 2.3 Directional Camera & ViewModel Impulses
Let $k = s \cdot k_{\text{armor}} \cdot k_{\text{access}}$:
- **Camera Roll (`Z` deg, tilts away from impact):**
  $$\text{CamRoll} = -d_{\text{right}} \cdot 8.5^\circ \cdot k$$
- **Camera Pitch (`X` deg, Rear hit nods head forward `+Pitch`; Front hit snaps head back `-Pitch`):**
  $$\text{CamPitch} = -d_{\text{fwd}} \cdot 5.5^\circ \cdot k$$
- **Camera Yaw (`Y` deg, subtle deflection away from side swipe):**
  $$\text{CamYaw} = -d_{\text{right}} \cdot 2.2^\circ \cdot k$$
- **Camera Positional Shove (`Local Z` meters):**
  $$\text{CamPosZ} = -d_{\text{fwd}} \cdot 0.045 \cdot k$$
- **ViewModel Flinch:** Counter-impulse injected into `CoopProceduralViewModelAnimator` (`Pos`: $(-d_{\text{right}} \cdot 0.018, -0.015, -0.025) \cdot s$, `Rot`: $(+3.5^\circ, -d_{\text{right}} \cdot 4.0^\circ, -d_{\text{right}} \cdot 6.5^\circ) \cdot s$).

#### 2.4 Anti-Stunlock Micro Hit-Slow (`HitSlowState`)
- On hit, if `cooldownRemaining <= 0`:
  - Set `slowMultiplier = 0.72f` (`28%` speed reduction), `slowTimer = 0.20f`, `cooldownRemaining = 0.65f` (prevents infinite stunlock when 4 zombies hit in rapid succession).
- Each frame (`dt` clamped to $[0, 0.05]$):
  - Smoothly recover `slowMultiplier` back to `1.0f` over `slowTimer` using smooth-step ease-out.

#### 2.5 Asymmetric Gamepad Rumble Weights
- Left motor (low-frequency thud): $M_L = \text{Clamp}((0.55 - 0.45 \cdot d_{\text{right}}) \cdot s, 0.15, 0.90)$
- Right motor (high-frequency slash): $M_R = \text{Clamp}((0.55 + 0.45 \cdot d_{\text{right}}) \cdot s, 0.15, 0.90)$
- Duration: `0.14s`–`0.22s` scaled by $s$, hard-stopped on `OnDisable()`.

---

### 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/DamageFeedbackDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerDamageFeedbackBus.cs` | Create | Local-only event bus (`#if LS_HAS_NGO` `IsOwner` guard) |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDamageCameraPunchReceiver.cs` | Create | Drives `HeadBobPivot` & `CoopProceduralViewModelAnimator` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopHitSlowController.cs` | Create | Modulates player locomotion speed (`0 B/frame` GC) |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopGamepadHapticsController.cs` | Create | New Input System `Gamepad.current` only |
| **Runtime** | Existing Player Health / Damage Receiver | Extend | Emit `DamageFeedbackEvent` with attacker world pos & AP/HP split |
| **Tests** | `Tools/CzDomainVerify/DamageFeedbackDomainTests.cs`, `CoopDamageFeedbackPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

```csharp
// Namespace: LastSignal.CoopZombies.Domain (NO UnityEngine references)
public enum DamageSector : byte { Front = 0, Right = 1, Rear = 2, Left = 3 }

public struct DamageFeedbackEvent
{
    public Float3 AttackerWorldPos;
    public float HealthDamage;
    public float ArmorDamage;
    public float RemainingHealthNormalized; // [0..1]
    public float RemainingArmorNormalized;  // [0..1]
    public bool IsLethalOrDowning;
    public byte AttackerArchetypeId;        // 0=Standard, 1=Stalker, 2=Brute, 3=Crawler
}

public struct DirectionalHitImpulse
{
    public float AzimuthRad;
    public DamageSector Sector;
    public Float3 CameraRotImpulseDeg;
    public Float3 CameraPosImpulse;
    public Float3 ViewModelPosImpulse;
    public Float3 ViewModelRotImpulseDeg;
    public float LeftMotorRumble;
    public float RightMotorRumble;
    public float RumbleDurationSec;
}
```

---

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — Pure C# `DamageFeedbackDomain.cs`:** Implement `DamageFeedbackEvent`, `DirectionalHitImpulse`, `HitSlowState`, and `DamageFeedbackCalculator.Compute(...)` strictly following Section 2 math.
- **`WP-02` — Authoritative `CoopPlayerDamageFeedbackBus.cs`:** Wire the existing player health/damage receiver to emit `DamageFeedbackEvent` (including `AttackerWorldPos`, `HealthDamage`, `ArmorDamage`, `RemainingHealthNormalized`, `IsLethalOrDowning`) strictly for the local owner (`#if LS_HAS_NGO` `IsOwner`, defaulting `true` in Solo).
- **`WP-03` — Directional Camera Punch & ViewModel Flinch (`CoopDamageCameraPunchReceiver.cs`):** Inject `CameraRotImpulseDeg` and `CameraPosImpulse` into `CoopHeadBobController` (`HeadBobPivot` springs) and `ViewModelPosImpulse`/`ViewModelRotImpulseDeg` into `CoopProceduralViewModelAnimator`, respecting `Reduced Camera Shake`.
- **`WP-04` — Anti-Stunlock Micro Hit-Slow (`CoopHitSlowController.cs`):** Integrate `HitSlowState` multiplier into the player locomotion controller so hits feel weighty (`0.20s` @ `0.72x` speed) with a `0.65s` anti-stunlock cooldown.
- **`WP-05` — Asymmetric New Input System Haptics (`CoopGamepadHapticsController.cs`):** Drive `Gamepad.current.SetMotorSpeeds(left, right)` safely with automatic timer decay and mandatory `SetMotorSpeeds(0f, 0f)` in `OnDisable()`, `OnApplicationPause()`, and `OnNetworkDespawn()`.
- **`WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits:** Validate rear/left/right/front azimuth math, anti-stunlock cooldown, accessibility scaling, `0 B/frame` GC, and clean teardown.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-FEEL-01)
You are a Principal Unity Gameplay Feel, Camera Systems & Netcode-Safe Architecture Engineer executing **Sprint `S-FEEL-01` — Damage Feedback Contract, Directional Camera/ViewModel Flinch, Micro Hit-Slow & Asymmetric Haptics** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, Phase `P03`, Target Gate `G3`).

Your mission is to make every zombie hit viscerally felt—especially attacks from behind—by implementing:
1. Pure C# `DamageFeedbackDomain.cs` (`LastSignal.CoopZombies.Domain`) computing local-space hit azimuth, sector (`Front/Right/Rear/Left`), camera/ViewModel impulses, anti-stunlock `HitSlowState`, and asymmetric rumble weights.
2. Local-owner `CoopPlayerDamageFeedbackBus.cs` emitting `DamageFeedbackEvent` (attacker world position, AP vs. HP split, remaining HP%, lethal/downing flag) for `S-FEEL-01`, `S-FEEL-02`, and `S-FEEL-03`.
3. `CoopDamageCameraPunchReceiver.cs` injecting directional punch into `HeadBobPivot` (`CoopHeadBobController`) and weapon flinch into `CoopProceduralViewModelAnimator` (respecting `Reduced Camera Shake`).
4. `CoopHitSlowController.cs` applying a `0.20s` `0.72x` micro hit-slow with a `0.65s` anti-stunlock cooldown.
5. `CoopGamepadHapticsController.cs` driving asymmetric New Input System `Gamepad.current` rumble with guaranteed zero-rumble teardown on `OnDisable()`.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** add custom scripts under `Assets/ThirdParty/`.
- **Assembly Boundaries:** `DamageFeedbackDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Zero `UnityEngine.Input.` calls anywhere. Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()` / `FixedUpdate()`. Cache all references in `Awake()`. Zero LINQ, zero boxing, zero closures in tick loops.
- **Co-op Isolation:** Remote clients (`!IsOwner`) MUST NEVER receive local camera punch, hit-slow, or gamepad rumble when a teammate is hit.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-feel-01-directional-hit-flinch-haptics`.
2. Run Bucket A baseline audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect existing player health/damage receiver, `CoopHeadBobController`, `CoopProceduralViewModelAnimator`, and player movement speed controller.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Implement `DamageFeedbackDomain.cs` (`DamageSector`, `DamageFeedbackEvent`, `DirectionalHitImpulse`, `HitSlowState`, `DamageFeedbackCalculator`) in `LastSignal.CoopZombies.Domain` with exact azimuth/sector/impulse/anti-stunlock math and `dt` clamping `[0, 0.05]`.
- **WP-02:** Implement `CoopPlayerDamageFeedbackBus.cs` and wire the player damage pipeline to emit `DamageFeedbackEvent` with attacker world position and AP/HP split (local owner only).
- **WP-03:** Implement `CoopDamageCameraPunchReceiver.cs` injecting directional impulses into `HeadBobPivot` and `CoopProceduralViewModelAnimator` (scaled to `0.25x` when `Reduced Camera Shake` is enabled).
- **WP-04:** Implement `CoopHitSlowController.cs` integrating `HitSlowState` (`0.72x` for `0.20s`, `0.65s` cooldown) into player movement speed cleanly.
- **WP-05:** Implement `CoopGamepadHapticsController.cs` using `UnityEngine.InputSystem.Gamepad.current` with asymmetric motor weights and mandatory `SetMotorSpeeds(0f, 0f)` in `OnDisable()` / `OnApplicationPause()`.
- **WP-06:** Add `DamageFeedbackDomainTests.cs` (`.NET 9`) and `CoopDamageFeedbackPlayModeTests.cs` (`0 B/frame` GC, rear/left/right impulse sign verification, anti-stunlock cooldown, remote isolation) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if live Unity Editor is unavailable.
```