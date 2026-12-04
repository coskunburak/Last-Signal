# GEMINI NEON META-PROMPT — `S008` (`MRPoly ViewModels, FirstPersonWeaponGrip & ADS/Sway/Kick Rigging`) Master Execution Prompt Üretimi

> Aşağıdaki prompt bloğunu doğrudan **Gemini Neon**'a yapıştır (`S008_Repo_GroundTruth_Handoff.md` dosyasını da bağlam/ek olarak ver). Gemini Neon, otonom kodlama ajanına doğrudan verilecek sıfır-halüsinasyonlu **`s008_master_execution_prompt.md`** belgesini üretecektir.

---

```markdown
You are a **Principal Unity 6 / C# Systems Architect & Prompt Engineer**.
Your task is to author a single, self-contained, zero-hallucination **Master Execution Prompt** (`s008_master_execution_prompt.md`) that an autonomous coding agent will execute end-to-end to implement **`S008` (MRPoly ViewModels, CoopFirstPersonWeaponGrip, URP Overlay Camera Anti-Wall-Clip & ADS/Sway/Kick Rigging)** for **Project: Last Signal** (`Phase P01 -> Gate G1`).

### INPUT SOURCE OF TRUTH (USE ONLY THIS + EXISTING REPO TRUTH)
Read and treat `/Users/burakcoskun/Last Signal/S008_Repo_GroundTruth_Handoff.md` as 100% authoritative ground truth.
You MAY also reference `Docs/05_Production_Plan/sprints/S008_MRPoly_ViewModels_and_FirstPersonGrip.md` for high-level sprint intent ONLY — **NEVER copy its stale Section 10.2 LayerMasks, stale Section 11 test code, or class-name assumptions!**

### CRITICAL ARCHITECTURAL CONSTRAINTS TO ENFORCE IN THE OUTPUT PROMPT
1. **Assembly & Static Audit Firewalls (`cz-s001` & `cz-s002`):**
   - `LastSignal.CoopZombies.Domain.asmdef` & `LastSignal.CoopZombies.Tests.asmdef` MUST remain `"noEngineReferences": true`.
   - `LastSignal.CoopZombies.Runtime.asmdef` ALREADY references `Unity.RenderPipelines.Core.Runtime` and `Unity.RenderPipelines.Universal.Runtime` — use `UniversalAdditionalCameraData`, `CameraRenderType.Overlay`, and `cameraStack` directly inside `LastSignal.CoopZombies.Runtime` without referencing `LastSignal.Runtime`!
   - Never allow `LastSignal.Runtime` in `LastSignal.CoopZombies.Runtime.asmdef`, and NEVER allow the raw substring `UnityEngine.Input.` anywhere (even in comments) in `CoopZombies/Runtime/*.cs`, `Editor/*.cs`, or `Bridge/*.cs`.
   - Keep `Assets/ThirdParty/Weapons/` **100% read-only** (`ADR-012`): NEVER create scripts or edit prefabs inside `Assets/ThirdParty/`.
2. **Real Asset Ground Truth (`MRPoly` & `CrowbarLowPoly`):**
   - All `19/19` MRPoly materials ALREADY use `Universal Render Pipeline/Lit` (`0` pink pixels).
   - Map the 7 `BalanceCatalog` weapons deterministically to the real MRPoly prefabs (`Tactical Pistol (Black)`, `Tactical Pistol (Gold)`, `Assault Rifle (Black-White)`, `Pump Shotgun (Black)`, `Assault Rifle (Black-Orange)`, `Assault Rifle (Brown-Gold)`, `Assault Rifle (Blue)`).
   - `CrowbarLowPoly/source/Crowbar.zip` is **unextracted** (`Crowbar.fbx` does NOT exist on disk!). Generate a clean URP Lit procedural proxy prefab `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_Crowbar_Proxy.prefab` registered under `"wpn_crowbar_melee"` in `CoopPolygonThemeCatalog.asset` so `S009` swaps cleanly with zero code changes.
   - Normalized wrapper prefabs MUST be generated via an `-executeMethod`-callable Editor script (`CoopS008ViewModelAuthoringMenu.cs`) under `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/` and registered into `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.
3. **Avoid Class Collision with `LastSignal.FirstPersonWeaponGrip`:**
   - `Assets/LastSignal/Scripts/Runtime/Character/FirstPersonWeaponGrip.cs` ALREADY EXISTS in `LastSignal.Runtime` and enforces 15-finger Generic-rig IK (`ValidAuthoring`).
   - Implement `CoopWeaponViewModelRig` and `CoopFirstPersonWeaponGrip` inside `LastSignal.CoopZombies.Runtime` (zero arm-skeleton dependency, `0 B/frame` steady-state GC, exact sight-alignment math proven in `WeaponViewPresenter.cs` lines 121–130 working cleanly across `75°–105°` FOV).
4. **Dedicated URP Layer `29` (`FirstPersonViewmodel`) Anti-Wall-Clip Camera:**
   - `ProjectSettings/TagManager.asset` ALREADY defines Layer `29` = `FirstPersonViewmodel`.
   - Implement `CoopViewModelCameraRig` (`Runtime`) to exclude Layer `29` from `Main Camera`, configure a child `ViewModelCamera` (`CameraRenderType.Overlay`, `cullingMask = 1 << 29`, `nearClipPlane = 0.01f`, `farClipPlane = 10f`), append it to `Main Camera`'s `UniversalAdditionalCameraData.cameraStack` idempotently, and sync FOV safely.
   - Update `CoopZombiesArenaAuthoringMenu.BuildPlayableArena()` so `CZ_Arena_AshCreek.unity` includes `CoopViewModelCameraRig`, `CoopFirstPersonWeaponGrip`, and `WeaponRuntimeAdapter`.
5. **Unity `6000.5.0f1` Compiler & Test Segregation Rules:**
   - NEVER use `Object.GetInstanceID()` (`CS0619` error) or `FindObjectsSortMode` (`CS0618` warning). Qualify `UnityEngine.Object.DestroyImmediate` whenever `using System;` is present.
   - Pure C# Domain tests (`AdsDurationSeconds` `0.14s–0.24s`, `DeadEye` `0.70x` ADS speed, `tr-TR`/`en-US` checksum invariance) go in `Assets/LastSignal/Scripts/Tests/CoopZombies/WeaponAdsDurationDomainTests.cs` (`public sealed class`, NO `[TestFixture]`).
   - Unity PlayMode tests (`CoopViewModelAdsPlayModeTests.cs`) go in `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/` (`LastSignal.CoopZombies.PlayModeTests.asmdef`).
   - Do NOT hand-craft `.meta` files under `Assets/`; let Unity `6000.5.0f1` `-batchmode` generate them, and NEVER write XML/logs into repo root or touch `Temp/UnityLockfile`.

### OUTPUT STRUCTURE REQUIRED (MIRROR `s005_s006_s007_master_execution_prompt.md`)
Generate the complete Markdown prompt ready to save as `s008_master_execution_prompt.md` with:
1. **Header & Verified Repo Baseline** (`2026-12-03`, Unity `6000.5.0f1`, `URP 17.5.0`, `.NET 9`, `41/41` Domain/EditMode, `5/5` PlayMode).
2. **SECTION 1 — Role, Exact `S008` Deliverables, Minimal-Context Allowlist & Strict Denylist**.
3. **SECTION 2 — Architectural Guardrails & Verified Ground-Truth Symbol / Asset Dictionary**.
4. **SECTION 3 — Exact File Creation / Modification Map & Authoritative C# Contracts** (`WeaponBallisticsSpec` `AdsDurationSeconds` + `DeadEye` `0.70x`, `CoopWeaponViewModelRig`, `CoopFirstPersonWeaponGrip`, `CoopViewModelCameraRig`, `CoopS008ViewModelAuthoringMenu`).
5. **SECTION 4 — Sequential Work Packages (`WP-01` through `WP-07`)** including headless `-executeMethod` generation of ViewModel prefabs + `CZ_Arena_AshCreek.unity` rebuild.
6. **SECTION 5 — Multi-Bucket Verification Matrix (`REQ-GOV-001`)**:
   - **Bucket A:** `python3 Tools/cz-ci-run-all.py` (`41 + N` / `41 + N PASS`, `0` issues).
   - **Bucket B (Headless Unity `6000.5.0f1` `-batchmode`):** `-executeMethod CoopS008ViewModelAuthoringMenu.BuildAndRegisterAllViewModels`, `-executeMethod CoopZombiesArenaAuthoringMenu.BuildPlayableArena`, EditMode (`LastSignal.CoopZombies.Tests`) + PlayMode (`LastSignal.CoopZombies.PlayModeTests`) inside `Docs/06_Implementation_Records/S008_Evidence/` with `0` errors & `0` `LastSignal.*` warnings.
   - **Bucket B (Interactive Owner Playtest — `OWNER_PENDING`):** Visual smoke checklist in `CZ_Arena_AshCreek.unity` (no wall-clipping, clean iron-sight alignment, smooth ADS/bob/sway/kick, `0` pink pixels).
7. **SECTION 6 — Red-Flags & Mandatory Final Report Format**.

Be concrete, terse, and exact. Do not omit asset paths, namespace names, layer numbers, or exact CLI commands.
```
