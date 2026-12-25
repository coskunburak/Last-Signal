---
doc_id: LS-PLAN-SGORE04
sprint_id: S-GORE-04
project: Project Last Signal
version: 4.0.0
date: 2026-12-17
language: en
phase: P03
days: 2-3 Focused Engineering Days (~16-20 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Zero Paid POLYGON Before G3)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-COMBAT-001, REQ-AUDIO-001, REQ-UI-001, REQ-PERF-001, REQ-PERF-002, REQ-PERF-003, REQ-NET-001, REQ-GOV-001, ADR-001, ADR-002, ADR-008, ADR-012]
---

# `S-GORE-04` — Black Ops 6-Grade Critical Kill Dopamine Loop, Non-Linear Ballistic Dismemberment & Explosive Crunch Overhaul

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`) · NGO 2.x (`#if LS_HAS_NGO`)
> **Upstream Dependencies:** `S-FEEL-05` (`LocationalHitReactionDomain`, `CoopHitmarkerHud`), `S-FEEL-06` (`TriggerMicroHitstop`), `S-GORE-01` (`OrganicDismembermentDomain`, `CoopJaggedStumpPool`), `S-GORE-02` (`CoopRegionalRagdollController`), `S-GORE-03` (`CoopArterialSprayPool`, `CoopBallisticGibPool`, `CoopExpandingBloodDecalPool`, `CoopGoreCrunchAudioController`).

---

## 1. Executive Sprint Mission & The "Black Ops 6 Zombies" Dopamine Formula

### 1.1 Why Current Gore Still Feels Linear & Unsatisfying
Even with basic dismemberment and crunch audio in place, killing a zombie still feels **mechanical and linear** when:
1. **Uniform Detachment:** Heads and limbs pop with predictable, straight-line trajectories and identical timing instead of chaotic, caliber-dependent hydrostatic bursts.
2. **Missing "Relief / Release" Payoff:** In *Call of Duty: Black Ops 6 Zombies*, killing a zombie—especially with a **Critical Kill (Headshot)**—triggers an unmistakable **neurological tension-release loop**:
   - **Audio Relief:** A hyper-crisp, pitch-escalating **5-layer Critical Kill audio stack** (Sub-bass pressure pop + dry bone snap + wet hydrostatic burst + *the iconic BO6 metallic/crystalline "Kill-Confirm Relief Chime"* that subtly pitches up on rapid multi-kills!).
   - **Visual Pop:** An instantaneous **Red/Gold Critical Hitmarker** that snaps outward (`1.55x -> 1.0x`) with a micro-rotation kick, paired with a crisp **Critical Kill Feed / +SP Pop** and an explosive crimson mist cloud that catches the flashlight and muzzle strobe.
   - **Kinetic Chaos (Anti-Linear):** Instead of a clean straight-line cut, the bullet transfers **asymmetric rotational torque + upward loft + chaotic multi-velocity gib scatter** (fast bone splinters + medium flesh chunks + slow heavy mist), while the corpse collapses with **momentum-preserving directional ragdoll launch** (not a canned animation).
   - **Tactile Micro-Feedback:** A subtle `22ms` local-only ViewModel/crosshair micro-hitstop + `0.6°` FOV/camera relief kick on critical kills (strictly `0` `Time.timeScale` mutation so 4P co-op stays rock solid).

### 1.2 Sprint Mission Statement (`S-GORE-04`)
Upgrade *Last Signal*'s existing gore and kill-feedback pipeline into a **Black Ops 6 Zombies-caliber, zero-allocation (`0 B/frame` GC) Critical Kill & Explosive Dismemberment System** across 6 synchronized pillars:
1. **Non-Linear Ballistic Scatter Domain (`Bo6KillFeelDomain.cs`):** Pure C# deterministic solver computing **3-tier chaotic gib velocities** (fast bone shards, medium wet chunks, heavy lobbed meat), **asymmetric ragdoll spin-torque**, **multi-kill combo pitch escalation** (kills within `2.2s` escalate the relief chime pitch cleanly), and **caliber-weighted hydrostatic explosion radii**.
2. **5-Layer BO6 "Critical Kill & Relief" Audio Stack (`CoopBo6KillAudioController.cs`):** Adds the signature **Tension-Release Kill-Confirm Chime** (distinct for Standard Kill vs. Critical Headshot Kill vs. Multi-Kill Streak) layered with Sub-Bass Thump, Dry Cranial Snap, Wet Hydrostatic Pop, and delayed floor-splat drops.
3. **High-Contrast Critical Hitmarker & Kill-Relief HUD (`CoopBo6HitmarkerHud.cs`):** Upgrades `CoopHitmarkerHud` with a dedicated **Critical Kill Pop** (crimson-gold double-X expansion + `12°` micro-twist + crisp `0.18s` decay) and a zero-GC pooled **"+100 CRITICAL KILL" / "+SP"** micro-pop near the lower-right reticle periphery (never blocking aim).
4. **Hydrostatic Head-Pop & Chaotic Limb Explosion (`CoopExplosiveGoreOrchestrator.cs`):** Replaces any remaining linear detachment paths with a **3-wave explosive burst**:
   - *Frame 0 (`0ms`):* Instantaneous dark-crimson hydrostatic mist sphere + high-velocity bone splinters (`9–14 m/s`) + jagged stump snap + eye-glow extinguish + `22ms` local micro-hitstop.
   - *Frame 1–2 (`+16–32ms`):* Medium spinning flesh chunks (`4–8 m/s`, `±42°` asymmetric cone) + pressurized arterial jet (`1.25s`) + wall exit decal raycast.
   - *Sustained (`0.15–2.5s`):* Momentum-preserving ragdoll torque launch + expanding glossy floor blood pool (`0.25m -> 1.45m`).
5. **Tactile Kill-Confirm Camera/FOV Micro-Pulse:** A barely-conscious, ultra-clean `0.8°` FOV punch-in/out (`0.11s`) on Critical Kills (scaled `0.25x` under `Reduced Camera Shake`) that makes every headshot feel *weighty and final*.
6. **Full 1–4P Co-op Parity (`#if LS_HAS_NGO`) & `Reduced Gore` Safety:** Replicates explosive gore mode + quantized impact direction in `<= 6 bytes` (`<= 80 KB/s` budget), while keeping the relief chime, critical hitmarker, FOV micro-pulse, and micro-hitstop **strictly local to the killer (`IsOwner`)**.

---

## 2. Mathematical Model (`Bo6KillFeelDomain.cs`)

All deterministic math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`). Clamp `dt` to $[0.0, 0.05]$ seconds everywhere.

### 2.1 Multi-Kill Combo & Relief Chime Pitch Escalation
In *Black Ops 6 Zombies*, mowing down a train of zombies with rapid headshots feels intoxicating because the kill-confirm chime subtly climbs in pitch with each consecutive kill within a `2.20s` window:
- Maintain `ComboCount` $\in [0, 6]$ and `ComboWindowRemainingSec` (`2.20f` reset on each kill).
- Relief chime pitch multiplier:
  $$P_{\text{chime}}(\text{combo}, \text{isCrit}) = \left(\text{isCrit} \;?\; 1.04 : 0.94\right) + 0.045 \cdot \min(\text{combo}, 6)$$
  *(Clamped to $[0.94, 1.32]$ so it sounds musical and crisp, never shrill.)*

### 2.2 Non-Linear 3-Tier Ballistic Gib Scatter (Anti-Linearity)
Instead of launching all gibs at the same speed along a narrow straight line, `Bo6KillFeelDomain` partitions `N = 10` head-pop gibs (or `N = 5` limb-sever gibs) into **3 ballistic tiers** using a deterministic Xorshift32 seed:

| Gib Tier | Share of `N` | Speed Multiplier ($v / v_{\text{caliber}}$) | Cone Half-Angle | Upward Loft | Angular Spin | Visual Role |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Tier 0 — Bone Splinters** | `30%` | `1.35 – 1.75x` | `±18°` | `+0.20` | `720–1200°/s` | High-velocity forward exit shards |
| **Tier 1 — Wet Flesh Chunks** | `50%` | `0.75 – 1.25x` | `±38°` | `+0.45` | `420–840°/s` | Chaotic mid-cone explosive meat |
| **Tier 2 — Heavy Lobbed Gore** | `20%` | `0.35 – 0.65x` | `±58°` | `+0.75` | `180–420°/s` | High-arc chunks that plop loudly nearby |

For each gib $i$, given unit bullet direction $\vec{b}$ and caliber base speed $v_{\text{caliber}}$ (`M9 = 5.2 m/s`, `M870 = 8.8 m/s`, `ArcDisruptor = 7.0 m/s`):
$$\vec{d}_i = \text{Normalize}\left(\vec{b} + (0, \text{loft}_i, 0) + \vec{\epsilon}_i(\theta_{\text{tier}})\right), \qquad \vec{v}_i = \vec{d}_i \cdot v_{\text{caliber}} \cdot m_i$$

### 2.3 Asymmetric Ragdoll Torque & Momentum Transfer
To kill linear/stiff ragdoll falls, compute both a **linear exit impulse** and an **off-center rotational torque** based on the struck zone (`Head`, `LeftUpperArm`, `RightUpperArm`, `LeftLeg`, `RightLeg`, `Torso`):
- **Linear Impulse:** $\vec{J}_{\text{lin}} = \vec{b} \cdot J_{\text{caliber}} \cdot M_{\text{zone}} + (0, J_{\text{up}}, 0)$
- **Spin Torque ($\vec{\tau}$):**
  - `LeftUpperArm` / `LeftShoulder`: `+Y` counter-clockwise spin (`+28 N·m·s`)
  - `RightUpperArm` / `RightShoulder`: `-Y` clockwise spin (`-28 N·m·s`)
  - `Head` (Critical): `-X` violent backward snap (`-22 N·m·s`) + slight random `±Y` twist
  - `Legs`: `+X` forward-downward sweep (`+26 N·m·s`) kicking feet out from under torso
- **Hard Safety Clamp:** Post-impulse ragdoll bone linear velocity is strictly clamped to `<= 9.5 m/s` to prevent wall-tunneling or spaghetti stretching.

### 2.4 Critical Kill FOV Relief Micro-Pulse
On a Critical Kill (`IsCriticalKill == true`):
- Trigger a `0.11s` ultra-clean FOV delta: quick punch-in (`-0.85°` over `0.025s`) followed by smooth ease-out release back to `0.0°` over `0.085s`.
- Under `Reduced Camera Shake`, scale amplitude to `0.25x` (`-0.21°`).

---

## 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/Bo6KillFeelDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBo6KillAudioController.cs` | Create | 5-layer zero-GC kill/relief audio + combo pitch |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBo6HitmarkerHud.cs` | Create / Extend `CoopHitmarkerHud` | Crimson-Gold Critical X + pooled `+SP CRITICAL` pop (`0 B/frame` GC) |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExplosiveGoreOrchestrator.cs` | Create | 3-wave hydrostatic head-pop, 3-tier gibs, torque ragdoll & FOV pulse |
| **Runtime** | `CoopRegionalRagdollController.cs`, `CoopBallisticGibPool.cs` | Extend | Accept 3-tier gib impulses & asymmetric spin torque |
| **Tests** | `Tools/CzDomainVerify/Bo6KillFeelDomainTests.cs`, `CoopBo6KillFeelPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

### Authoritative Pure C# Domain Contracts (`LastSignal.CoopZombies.Domain`)
```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum KillFeedbackType : byte
    {
        StandardKill       = 0,
        CriticalHeadKill   = 1,
        LimbSeverKill      = 2,
        ExplosiveOverkill  = 3
    }

    public enum GibBallisticTier : byte
    {
        FastBoneSplinter = 0,
        MediumWetChunk   = 1,
        HeavyLobbedGore  = 2
    }

    public readonly struct Bo6GibBurstSample
    {
        public readonly GibBallisticTier Tier;
        public readonly Float3 LinearVelocity;
        public readonly Float3 AngularVelocityDeg;
        public readonly float ScaleMultiplier;
    }

    public readonly struct Bo6KillConfirmOutput
    {
        public readonly KillFeedbackType FeedbackType;
        public readonly float ReliefChimePitch;
        public readonly float HitmarkerScalePunch; // 1.25f standard, 1.55f critical
        public readonly float HitmarkerTwistDeg;   // 0f standard, 12f critical
        public readonly float FovPulseDeg;         // 0f standard, -0.85f critical
        public readonly float MicroHitstopSec;     // 0.022f critical, 0f standard
        public readonly int GibCount;              // 10 head-pop, 5 limb-sever
    }

    public struct KillComboState
    {
        public int ComboCount;
        public float WindowRemainingSec;

        public Bo6KillConfirmOutput RegisterKill(KillFeedbackType type, bool reducedCameraShake);
        public void Step(float dt); // Clamps dt <= 0.05f; resets ComboCount when WindowRemainingSec <= 0
        public void Reset();
    }
}
```

---

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `Bo6KillFeelDomain.cs` (Combo Pitch, 3-Tier Scatter & Ragdoll Torque)
- Implement `KillComboState`, `Bo6KillConfirmOutput`, `Bo6GibBurstSample`, and deterministic 3-tier ballistic gib scatter (`Xorshift32` seeded, `0` allocations, zero NaN/Infinity).
- Implement asymmetric zone-based ragdoll torque (`ComputeRagdollTorqueImpulse(...)`) strictly clamped `<= 9.5 m/s`.

### `WP-02` — 5-Layer BO6 Kill & Relief Audio Stack (`CoopBo6KillAudioController.cs`)
- Layer 1 (`+0ms`): Sub-Bass Pressure Pop (`55–110 Hz`).
- Layer 2 (`+0ms`): Crisp Dry Cranial/Bone Snap.
- Layer 3 (`+16ms`): Wet Hydrostatic Flesh Burst.
- Layer 4 (`+20ms`): **BO6 Signature Tension-Release Kill-Confirm Chime** (distinct subtle metallic/crystalline confirmation tone scaled by `ReliefChimePitch` from `KillComboState`, strictly 2D on the killer's local client!).
- Layer 5 (`+150..350ms`): Spatialized wet gib floor-drop plops.
- Synthesize crisp procedural fallback `AudioClip`s once in `Awake()` if custom WAVs are not yet present (zero runtime GC after `Awake()`).

### `WP-03` — High-Contrast Critical Hitmarker & Pooled `+CRITICAL KILL` HUD (`CoopBo6HitmarkerHud.cs`)
- Upgrade/wrap `CoopHitmarkerHud` with a **Critical Kill Double-X Pop** (Crimson `#FF2424` outer ticks + Gold `#FFD166` inner flash, `1.55x -> 1.0x` scale punch, `12°` micro-twist, `0.18s` decay).
- Add a pre-allocated pool of `4` lightweight micro-pop labels (e.g., `+115 CRITICAL` / `+90 KILL` using pre-cached/zero-alloc `char[]` or TMP `SetText` formatting—**zero `string` concatenation in `Update()`**) near the lower-right reticle periphery that float upward `24 px` and fade over `0.75s`.

### `WP-04` — 3-Wave Hydrostatic Head-Pop & Asymmetric Ragdoll Torque (`CoopExplosiveGoreOrchestrator.cs`)
- Orchestrate the full anti-linear explosion on fatal headshots / limb severs:
  - Launch `10` (Head-Pop) or `5` (Limb-Sever) 3-tier gibs through `CoopBallisticGibPool` (fast splinters + mid chunks + lobbed heavy gore).
  - Trigger dense dark-crimson hydrostatic blood mist + stump-attached pressurized arterial jet (`CoopArterialSprayPool`) + wall exit splatter + expanding glossy floor blood pool (`CoopExpandingBloodDecalPool`, `Smoothness 0.90`).
  - Apply asymmetric linear + spin torque impulse to `CoopRegionalRagdollController` (clamped `<= 9.5 m/s`).
  - Trigger `22ms` local-only ViewModel micro-hitstop (`CoopProceduralViewModelAnimator.TriggerMicroHitstop(0.022f)`, **NEVER** `Time.timeScale`) + `0.11s` FOV relief micro-pulse (respecting `Reduced Camera Shake`).

### `WP-05` — 4P Co-op Killer-Only Isolation (`#if LS_HAS_NGO`) & `Reduced Gore` Parity
- Under `#if LS_HAS_NGO`: replicate explosive gore trigger + quantized bullet direction (`<= 6 bytes`, `<= 80 KB/s`) so all 4 players see identical 3-tier gibs, mist, arterial jets, and torque ragdolls.
- Keep the **BO6 Relief Chime**, **Critical Hitmarker**, **`+CRITICAL` pop**, **FOV micro-pulse**, and **`22ms` micro-hitstop** **strictly local to the killer (`IsOwner`)**.
- Wire `Reduced Gore` cleanly: suppresses gibs/stumps/blood decals while preserving the full BO6 relief chime, critical hitmarker, and crisp kill-confirm satisfaction.

### `WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits
- Implement `Bo6KillFeelDomainTests.cs` (`Tools/CzDomainVerify/`):
  - Consecutive kills within `2.2s` escalate `ReliefChimePitch` monotonically up to cap `1.32f`; waiting `> 2.2s` resets `ComboCount` to `0`.
  - 3-tier gib burst produces exact tier distribution (`30% / 50% / 20%`), bounded speeds, and zero NaN/Infinity.
  - Asymmetric ragdoll torque produces opposite-sign yaw spins for `LeftUpperArm` vs. `RightUpperArm`.
- Implement `CoopBo6KillFeelPlayModeTests.cs`:
  - Critical kill triggers hitmarker pop, FOV pulse (returning cleanly to base FOV), and `0 B/frame` GC (`GC.GetTotalAllocatedBytes`) with `Time.timeScale == 1.0f`.
  - `Reduced Gore` suppresses gore VFX while preserving audio/HUD kill confirmation.
- Run Bucket A audits (`cz-s001`, `cz-s002`, `dotnet test`).

---

## 5. Multi-Bucket Verification Matrix (`REQ-GOV-001`)

| Test ID | Bucket | Scenario | Pass Assertion |
|---|---|---|---|
| `SGORE04-T01` | **Bucket A** | `cz-s001`, `cz-s002`, `.NET 9` `CzDomainVerify` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed |
| `SGORE04-T02` | **Bucket B** | Unity `6000.5.0f1` Compile + EditMode/PlayMode `CoopBo6KillFeelPlayModeTests` | `0` errors/warnings, `0 B/frame` GC, `Time.timeScale == 1f` |
| `SGORE04-T03` | **Bucket B** | Live PlayMode Feel Check (`M9` & `M870` headshots + multi-kill streak) | Non-linear 3-tier burst, audible BO6 relief chime escalation, visceral ragdoll spin |
| `SGORE04-T04` | **Bucket C** | Unity 6 MPPM 4P (`120 ms` RTT, `2%` loss) | Synced gore `<= 80 KB/s`, killer-only chime/hitmarker/FOV pulse |
| `SGORE04-T05` | **Bucket D** | Windows DX11/DX12 Standalone Profiler (deferred `S054`/`S064` per `ADR-012`) | `p95 <= 16.67 ms`, `<= 150` Draw Calls, `0` pink shaders |