# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-CHAR-06: FULL-BODY 3D CHARACTER, DUAL-RIG SPLIT & SYNTY POLYGON STARTER PACK INTEGRATION)

You are a Principal Unity Character Rigging, Animation IK, URP Rendering & Netcode Engineer executing **Sprint `S-CHAR-06` (`LS-PLAN-SCHAR06`, Phase `P03`, Target Gate `G3`)** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, `CZ_Arena_AshCreek.unity`).

## PROBLEM STATEMENT

Currently, `CoopPlayer` renders only floating First-Person ViewModel arms, a pistol, and a flashlight cone—there is **no full 3D character body** visible in Scene View, Spectator/Death cameras, real-time shadows, or to 4P Co-op teammates. The user has imported the free **Synty POLYGON Starter Pack** into `Assets/ThirdParty/` as the prototype/production baseline before future paid POLYGON upgrades.

## SPRINT MISSION (`S-CHAR-06`)

Implement an AAA **Dual-Rig Full-Body 3D Character System** (`0 B/frame` GC, `D-001` zero-code future POLYGON swap):

1. **Pure C# `ThirdPersonPostureDomain.cs`** (`LastSignal.CoopZombies.Domain`): Deterministic 8-way planar locomotion blend (`SmoothedMoveX/Y`), crouch weight, upper-body aim pitch distribution (`Spine 30%`, `UpperChest 40%`, `Head 30%`), `LeftHandIkWeight` reload blending, and `4-byte` quantized network pack/unpack.

2. **Synty POLYGON Starter Pack Binding via `CoopPolygonThemeCatalog.asset` (`D-001`):** Resolve the free Synty Humanoid character prefab from `Assets/ThirdParty/` through `CoopPolygonThemeCatalog.asset` (ZERO hardcoded paths, ZERO custom scripts in `Assets/ThirdParty/`, verified `URP 17.5.0` materials with `0` pink shaders).

3. **Dual-Rig Visibility & Grounded Shadow Split (`CoopThirdPersonBodyController.cs`):**

   * Spawn/parent the full 3D Synty character cleanly under `CoopPlayer/ThirdPersonBodyRoot` with feet grounded at `localPosition.y = 0`.

   * **Local Owner (`IsOwner`):** Keep FP ViewModel (`S-CHAR-05.1`) crisp with `ShadowCastingMode.Off`, and set 3P Synty Body renderers to `ShadowCastingMode.ShadowsOnly` (casting a real full-body shadow in dark corridors with zero head/camera clipping!). Include a clean Inspector/debug `ForceVisibleInLocalView` toggle for 3D inspection.

   * **Remote Co-op Clients (`!IsOwner`):** Disable FP ViewModel and render the full 3D Synty Body with `ShadowCastingMode.On`.

4. **Tactical Upper-Body Aim Pitch, World Weapon Socket & Two-Handed Grip IK (`CoopThirdPersonWeaponIkDriver.cs`):**

   * Mount a world-space weapon visual (`M9 Tact-9mm`, `M870 Pump`, `wpn_arc_disruptor`) onto the character's Humanoid `RightHand` bone socket, syncing active weapon swaps cleanly.

   * Apply `SpinePitchDeg`, `UpperChestPitchDeg`, and `HeadPitchDeg` in `LateUpdate()` (after Animator) so the 3D character aims up/down accurately.

   * Drive Left-Hand support IK (`OnAnimatorIK` / procedural two-bone alignment) to the weapon's support grip point, smoothly blending `LeftHandIkWeight -> 0` during reload.

# 1. ENGINE BASELINE & NON-NEGOTIABLE GUARDRAILS

* **Engine & Rendering:** Unity `6000.5.0f1` · `URP 17.5.0` (`Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset`) · **New Input System ONLY** (`activeInputHandler: 1`). Zero Built-in/HDRP shaders (`0` pink pixels).

* **Asset-Free-First & ThirdParty Immutability (`ADR-012`, `cz-s001`):**

  * `0` paid POLYGON assets before Gate `G3` (free Synty POLYGON Starter Pack in `Assets/ThirdParty/` is authorized).

  * **NEVER** add custom scripts or modify vendor scripts inside `Assets/ThirdParty/`. Preserve all `.meta` GUIDs verbatim.

  * All Synty prefab references MUST flow through `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` (`D-001`) so upgrading to paid `POLYGON - Apocalypse` / `Sidekick` later is a zero-code catalog swap.

* **Assembly Boundaries (`ADR-008`, `D-002`):**

  * `LastSignal.CoopZombies.Domain`: **Pure C# ONLY** (`"noEngineReferences": true`, `"references": []`). `ThirdPersonPostureDomain.cs` MUST NOT reference `UnityEngine` or `Unity.Netcode`. Use `System.MathF` and `CultureInfo.InvariantCulture`.

  * `LastSignal.CoopZombies.Runtime`: Zero `UnityEngine.Input.` calls. Isolate all NGO 2.x code behind `#if LS_HAS_NGO` so both Solo (`LocalLoopback`) and 4P Steam P2P compile cleanly with `0` errors and `0` warnings in `LastSignal.*`.

* **Zero-Alloc Steady State & Budgets (`REQ-PERF-001..003`):**

  * **0 B/frame GC** in `Update()` / `LateUpdate()` / `FixedUpdate()`. Cache all `Renderer[]`, Humanoid bone `Transform`s, and `Animator` parameter hashes (`Animator.StringToHash`) in `Awake()`.

  * Preserve `<= 150` Draw Calls, `<= 1.5 GB` VRAM, and `<= 80 KB/s` per-client network bandwidth.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT (RUN BEFORE ANY CODE EDITS)

1. Create/checkout feature branch `feat/s-char-06-fullbody-3d-synty-starter-rig`.

2. Run Bucket A baseline audits and confirm `100% PASS`:

   * `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`

   * `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`

   * `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`

3. Inspect:

   * `Assets/ThirdParty/` to locate the exact Synty POLYGON Starter Pack character prefab, Humanoid Avatar, and materials (verify URP `17.5.0` shader compatibility).

   * `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.

   * `CoopPlayer` prefab/hierarchy, `CoopProceduralViewModelAnimator.cs`, `CoopHeadBobController.cs`, and player locomotion/weapon equip controllers.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)

Execute in strict order. Zero TODOs, zero stubs, zero silent catch blocks.

### `WP-01` — Pure C# `ThirdPersonPostureDomain.cs`

* Implement `ThirdPersonStanceFlags`, `ThirdPersonPostureSnapshot`, `ThirdPersonPostureState` (8-way locomotion smoothing, crouch weight, `30% / 40% / 30%` aim pitch distribution clamped `±65°`, `LeftHandIkWeight` dip on `Reloading`/`Downed`), and `4-byte` quantized pack/unpack (`dt <= 0.05f`, zero NaN).

### `WP-02` — Synty Starter Pack URP Check & `CoopPolygonThemeCatalog` Wiring

* Locate the free Synty POLYGON Starter Pack Humanoid character prefab inside `Assets/ThirdParty/` and bind it into `CoopPolygonThemeCatalog.asset` (zero custom scripts in `Assets/ThirdParty/`).

* Verify its materials use `URP 17.5.0` Lit/Simple Lit (`0` pink shaders); if a URP material override is needed, place the URP material cleanly under `Assets/LastSignal/Materials/` and apply via catalog/controller without mutating vendor scripts.

### `WP-03` — Dual-Rig Visibility & Grounded Shadow Controller (`CoopThirdPersonBodyController.cs`)

* Spawn/attach the catalog-resolved Synty character under `CoopPlayer/ThirdPersonBodyRoot` grounded cleanly at `localPosition.y = 0`.

* Enforce Dual-Rig split:

  * `IsOwner == true`: FP ViewModel `ShadowCastingMode.Off`, 3P Body `ShadowCastingMode.ShadowsOnly` (with optional `ForceVisibleInLocalView` debug toggle for 3rd-person inspection).

  * `IsOwner == false`: FP ViewModel inactive, 3P Body `ShadowCastingMode.On`.

* Drive cached `Animator` locomotion parameters (`MoveX`, `MoveY`, `Crouch`, `Downed`) using pre-hashed IDs (`0 B/frame` GC).

### `WP-04` — Upper-Body Aim Pitch, World Weapon Socket & Two-Handed IK (`CoopThirdPersonWeaponIkDriver.cs`)

* Cache Humanoid `Spine`, `UpperChest` (fallback `Chest`), `Head`, `RightHand`, and `LeftHand` transforms in `Awake()`.

* Attach a world-space weapon visual (`M9`, `M870`, `wpn_arc_disruptor`) to the `RightHand` weapon socket, matching active weapon swaps cleanly (never duplicating local-only muzzle strobe lights on remote bodies unless intended).

* Apply `SpinePitchDeg`, `UpperChestPitchDeg`, and `HeadPitchDeg` additively in `LateUpdate()`, and drive Left-Hand support IK to the weapon's support grip point weighted by `LeftHandIkWeight`.

### `WP-05` — `#if LS_HAS_NGO` 4-Byte Posture Sync & Clean Teardown

* Replicate quantized posture (`sbyte MoveX`, `sbyte MoveY`, `sbyte AimPitch`, `byte StanceFlags` = `4 bytes`) cleanly within `<= 80 KB/s`.

* Ensure `OnDisable()` / `OnNetworkDespawn()` and respawn cleanly reset posture state and visibility without leaked objects.

### `WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits

* Implement `ThirdPersonPostureDomainTests.cs` (`Tools/CzDomainVerify/`):

  * Aim pitch `60°` distributes cleanly to `18° / 24° / 18°`; `120°` clamps cleanly to `±65°`.

  * `Reloading` flag smoothly lowers `LeftHandIkWeight` toward `0`.

  * `4-byte` quantized pack/unpack round-trips within `<= 1.5°` / `<= 0.02` tolerance with zero NaN.

* Implement `CoopThirdPersonBodyPlayModeTests.cs`:

  * Verifies `IsOwner` sets 3P body to `ShadowsOnly` and FP ViewModel to `Off`; `!IsOwner` sets 3P body to `On` and disables FP ViewModel.

  * Verifies steady-state `Update()` + `LateUpdate()` allocates **`0 B/frame` GC** (`GC.GetTotalAllocatedBytes`).

* Run Bucket A audits:

  * `python3 Tools/cz-s001-verify.py static-audit` -> MUST return `PASS_STATIC_AUDIT`

  * `python3 Tools/cz-s002-verify.py static-audit` -> MUST return `PASS_S002_STATIC_AUDIT`

  * `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> MUST return `0 Failed`

# 4. OUTPUT & REPORTING FORMAT (STRICT HONESTY — `REQ-GOV-001`)

Provide a concise engineering handoff report containing:

1. **Changed / Created Files** (exact paths, confirming `0` scripts added under `Assets/ThirdParty/`).

2. **Work Package Checklist (`WP-01` – `WP-06`)** with notes on which Synty Starter Pack character prefab was bound to `CoopPolygonThemeCatalog.asset`, URP material status, and Dual-Rig shadow configuration.

3. **Verification Results (Separated by Bucket):**

   * **Bucket A (Executed):** Exact CLI command outputs.

   * **Bucket B (Unity Editor PlayMode & Scene-View 3D Body Check):** Mark as `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor execution access—NEVER fabricate Test Runner or visual results.

   * **Bucket C (Unity 6 MPPM 4P):** Mark as `OWNER_VERIFICATION_REQUIRED` with manual verification steps (remote teammates see grounded 3D Synty operator aiming/crouching/holding weapon, `<= 80 KB/s`).