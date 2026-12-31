# MASTER SPRINT PROMPT — F4-S07: Controlled Tactical Micro-Destruction (Shootable Lamps, Crates, Glass & Pressurized Explosive Barrels) + 4-Byte Co-op Sync

## UNITY MCP EXECUTION PROTOCOL (LIVE EDITOR CONNECTED)
- A **live Unity 6000.5.0f1 Editor** instance is open with the **Unity MCP server running and connected**.
- **NEVER** launch a second Unity process via CLI (`-batchmode`) — it will fail due to the open Unity project lock.
- Perform ALL Unity Editor operations **directly via connected Unity MCP tools**:
  1. Write/modify all C# scripts, HLSL shaders, and test files on disk first (minimize repeated Domain Reloads while `Auto Refresh` is temporarily disabled).
  2. Trigger a single `AssetDatabase.Refresh` / script recompile via MCP, then read the Unity Console via MCP to confirm **0 C# compiler errors, 0 warnings, and 0 Metal/URP shader compilation errors**.
  3. Execute Editor `MenuItem` authoring commands directly via MCP — NEVER hand-edit raw `.unity` YAML or ask the user to click Unity menus manually.
  4. Execute every required **EditMode** and **PlayMode** test fixture directly through Unity MCP Test Runner tools and report exact pass/fail counts from live MCP output.
  5. Verify the Unity Editor is NOT stuck in Play Mode before completing the sprint.

---

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Gameplay Systems & Multiplayer Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op NGO 2.x + Solo Loopback Parity).

Rather than breaking structural bunker walls or corrupting `S039` NavMesh corridors, tactical horror-FPS immersion comes from **controlled, Synty-friendly micro-destruction** across 4 interactive prop archetypes that directly amplify combat, lighting, and Co-op teamwork:

1. **Shootable Lights / Emergency Bulbs (`DestructiblePropArchetype.LightFixture`):**
   - Shooting a ceiling/wall sconce or bulb (or hitting it with `Arc-Relay Disruptor`!) shatters the bulb glass (`CoopImpactDebrisPool` glass shards + spark burst!), transitions it from `Intact -> FlickeringDamaged -> Destroyed (Dark)`!
   - **Direct Synergy with *Last Signal*'s Dark Bunker Atmosphere:** Accidentally shooting out an emergency lamp during a frantic M870 firefight plunges that corner into sudden darkness, forcing reliance on tactical flashlights!
2. **Breakable Wooden Crates & Pallets (`DestructiblePropArchetype.WoodenCrate`):**
   - `80–120 HP`. Stage 0 (`Intact`) -> Stage 1 (`Damaged <= 50% HP`: swaps to cracked mesh/darkened tint + shakes + drops splinters) -> Stage 2 (`Destroyed 0 HP`: disables intact visual & collider, bursts 8–12 jagged splinters into `CoopImpactDebrisPool` + sawdust cloud + wood crack audio!).
   - An `M870 Pump` close blast (`144` structural damage) shatters a crate in **1 visceral shot**, while an `M9` takes 4–5 shots!
3. **Shatterable Glass Panes & Monitors (`DestructiblePropArchetype.GlassPane`):**
   - `15 HP` (shatters on 1 bullet from any caliber!). Instantly spawns tumbling glass shards, plays glass break cue, disables pane collider cleanly, and lets bullets pass through with `90%` energy (via Phase 1 `Glass` penetration!).
4. **Pressurized Fuel Barrels & Fire Extinguishers (`DestructiblePropArchetype.PressurizedExplosiveBarrel`):**
   - **2-Stage Tactical Risk-Reward:**
     - `Intact -> PuncturedIgnited (<= 65% HP)`: Bullet puncture ignites a **1.8s pressurized hissing flame/smoke jet** shooting out of the exact bullet hole point (`hitPoint`, `hitNormal`), giving players a dramatic split-second warning to step back or kite zombies into the blast zone!
     - `PuncturedIgnited -> Detonated` (after `1.8s` fuse OR immediate second heavy shot!): Triggers Host-authoritative **explosive AoE blast** (radius `5.5m`, heavy damage + explosive dismemberment to nearby zombies via `CoopZombieAgent.ApplyExplosiveBlastDamage(...)` + `CoopVfxPoolManager.SpawnExplosionBurst` + camera impulse + scorch decal!), turning arena barrels into high-skill Co-op horde traps!

### Co-op Netcode Rule (4-Byte Compact State Sync!)
- Only **Authoritative Host** (or Solo local player) computes HP depletion and barrel detonation damage!
- On stage change (`Intact -> Damaged/Ignited -> Destroyed`), broadcast a tiny **4-byte `DestructiblePropStateEvent`** (`ushort PropNetId, byte NewStage, byte Flags`) so all 4 Co-op clients shatter the exact same lamp/crate/glass or detonate the exact same barrel simultaneously—**0 bytes/frame when idle**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 7 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopImpactDebrisPool.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponNetworkBridge.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs`
6. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLethalThrowables.cs` *(inspect `ApplyExplosiveBlastDamage` call pattern only)*
7. `Assets/LastSignal/Scripts/Tests/CoopZombies/S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/DestructiblePropDomain.cs` *(CREATE — pure C# HP state machine, 4 archetype presets, fuse timer, 4-byte state packet codec)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDestructibleProp.cs` *(CREATE — MonoBehaviour component supporting all 4 archetypes + Synty mesh swap slots + light flicker/extinguish + pressurized jet + AoE blast)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDestructiblePropRegistry.cs` *(CREATE — zero-GC `IBallisticSurfaceImpactListener` + `ushort PropNetId` lookup & Host->Client 4-byte sync bridge)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/F4_S07_DestructibleProp_DomainTests.cs` *(CREATE)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F4_S07_MicroDestructionProps_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT make structural bunker walls (`Wall_*`, `Slab_*`, `Environment_BunkerCeiling_Temp`) destructible! Micro-destruction applies strictly to tagged `CoopDestructibleProp` objects so `S039` corridors & NavMesh remain 100% intact.
- Do NOT destroy `CoopDestructibleProp` GameObjects with `Object.Destroy()` mid-match — deactivate visuals & colliders cleanly (`ResetForNewMatch()` restores intact state in 1 call for clean match restarts!).
- Do NOT allocate managed memory during `OnBallisticSurfaceImpact` or fuse countdown (`0 B/frame` GC!).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `DestructiblePropDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/DestructiblePropDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

```csharp
public enum DestructiblePropArchetype : byte
{
    LightFixture = 0,
    WoodenCrate = 1,
    GlassPane = 2,
    PressurizedExplosiveBarrel = 3
}

public enum DestructiblePropStage : byte
{
    Intact = 0,
    DamagedOrIgnited = 1,
    Destroyed = 2
}

public readonly struct DestructiblePropStatePacket // Exactly 4 bytes on the wire!
{
    public readonly ushort PropNetId;
    public readonly byte Stage;
    public readonly byte Flags; // bit0: IsExplosionDetonation, bit1: IsArcShortCircuit
    public const int WireByteSize = 4;
}
```

Implement deterministic `DestructiblePropState` struct:
- Default HP by archetype:
  - `LightFixture`: `25f` (`Damaged/Flickering` at `<= 15f`, instant `Destroyed` if `isEnergyArc == true`!)
  - `WoodenCrate`: `90f` (`Damaged/Cracked` at `<= 45f`, `Destroyed` at `0f` -> 1 close M870 shotgun blast `144` shatters cleanly!)
  - `GlassPane`: `15f` (instant `Destroyed` on any bullet!)
  - `PressurizedExplosiveBarrel`: `80f` (`PuncturedIgnited` at `<= 55f` starting **`1.80s`** hissing fuse; `Destroyed/Detonated` when fuse reaches `0` OR HP drops to `0`!)
- `ApplyStructuralDamage(float damage, bool isEnergyArc, out bool stageChanged, out bool triggeredDetonation)`
- `StepFuse(float dt, out bool triggeredDetonation)`
- 4-byte `EncodePacket(Span<byte> dst)` / `TryDecodePacket(ReadOnlySpan<byte> src, out DestructiblePropStatePacket packet)` (little-endian, zero GC!).

### 3.2 `CoopDestructibleProp.cs` & `CoopDestructiblePropRegistry.cs`
1. **`CoopDestructibleProp.cs`:**
   - Serialized fields:
     - `ushort _propNetId` (auto-assigned deterministically if `0`)
     - `DestructiblePropArchetype _archetype`
     - `GameObject _intactVisualRoot`, `GameObject _damagedVisualRoot` *(optional Synty cracked prop swap)*, `GameObject _destroyedRemnantRoot` *(optional shattered base)*
     - `Collider[] _solidColliders` *(disabled cleanly on `Destroyed`)*
     - `Light _controlledLight` & `Renderer _bulbEmissiveRenderer` *(for `LightFixture`: flickers rapidly in `Damaged`, shuts off & clears emission via cached MPB on `Destroyed`!)*
     - `float _barrelBlastRadiusMeters = 5.5f`, `float _barrelBlastDamage = 260f`
   - Zero-GC AoE overlap buffer (`private static readonly Collider[] BlastOverlapBuffer = new Collider[32];` — pre-allocated, cleared on SubsystemRegistration!):
     - On `PressurizedExplosiveBarrel` detonation (Host/Solo authority): runs `Physics.OverlapSphereNonAlloc(transform.position, _barrelBlastRadiusMeters, BlastOverlapBuffer, ~0, QueryTriggerInteraction.Ignore)`, deduplicates `CoopZombieAgent`s via small pre-allocated `int[16]` hit ID buffer, calls `agent.ApplyExplosiveBlastDamage(...)` (or `ApplyDamage`), fires `CoopVfxPoolManager.Instance?.SpawnExplosionBurst(transform.position, _barrelBlastRadiusMeters)` and `CoopSpatialCameraImpulseDirector.TryTrigger(...)`!
   - `ApplyAuthoritativeStage(DestructiblePropStage stage, bool isExplosion, bool isArcShort)` -> used by Remote Clients upon receiving the 4-byte packet so visuals, debris, lights, and explosion VFX match Host identically!
   - `ResetForNewMatch()` -> restores `Intact` stage, re-enables colliders & lights, resets HP & fuse!
2. **`CoopDestructiblePropRegistry.cs`** (implements `IBallisticSurfaceImpactListener`):
   - Pre-allocated `CoopDestructibleProp[128]` array (zero Dictionary boxing/allocations on lookup!).
   - Listens to `CoopBallisticProjectilePool.Instance`: when `impact.HitCollider` belongs to a registered `CoopDestructibleProp` AND `!impact.IsRemoteCosmeticOnly`, routes `impact.StructuralDamage` + `caliber.IsEnergyScorch` directly into the prop!
   - Exposes `public event Action<DestructiblePropStatePacket> OnAuthoritativeStageChanged;` + `ApplyRemoteStagePacket(in DestructiblePropStatePacket packet)` for seamless NGO 2.x / transport integration!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`F4_S07_DestructibleProp_DomainTests.cs`)
1. `AllFourArchetypes_FollowExactHpStageFuseAndArcShortCircuitRules`
2. `DestructiblePropStatePacket_RoundTripsInExactlyFourBytes_ZeroAlloc`

### 4.2 PlayMode Tests (`F4_S07_MicroDestructionProps_PlayModeTests.cs`)
1. `ShootableLightFixture_FlickersOnLightHit_AndExtinguishesInstantlyOnArcDisruptor`: Verifies `Light.enabled == false` on Arc hit + debris emitted + `ResetForNewMatch()` restores light!
2. `WoodenCrate_ShattersInOneCloseM870ShotgunBlast_AndDisablesCollider`: Fires `wpn_m870_pump` at `2.5m` -> verifies `Stage == Destroyed`, collider disabled, and `CoopImpactDebrisPool.ActiveDebrisCount > 0`!
3. `PressurizedBarrel_IgnitesFuseOnFirstHit_ThenDetonatesAndDamagesNearbyZombie`: Fires 1 `AR-556` hit -> asserts `Stage == DamagedOrIgnited`; steps `1.85s` -> asserts `Stage == Destroyed` AND nearby `CoopZombieAgent` took blast damage!
4. `RemoteStageSyncPacket_ReplicatesDestructionIn4Bytes_WithZeroGc`: Encodes 4-byte packet from Host registry, decodes & applies on simulated remote prop, asserts identical `Destroyed` stage and `0L` GC bytes across 60 frames!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 7 read-only context files + target write files.
2. Implement `DestructiblePropDomain.cs`, `CoopDestructibleProp.cs`, `CoopDestructiblePropRegistry.cs`, and both test suites.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% pass rate on `F4_S07` (EditMode & PlayMode), `F3_S06`, `F3_S05`, `F2_S04`, `F1_S02`, `S039`, `CoopBallisticsPlayModeTests`.
5. Report exact pass counts and STOP cleanly before final Sprint F4-S08.
