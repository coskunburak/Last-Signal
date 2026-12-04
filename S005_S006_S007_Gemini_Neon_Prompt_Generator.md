# GEMINI NEON META-PROMPT — `S005 + S006 + S007` (`P01` Combat Core) Master Execution Prompt Üretimi

> Aşağıdaki prompt bloğunu doğrudan **Gemini Neon**'a yapıştır. Gemini Neon, repo dosyası okumadan yalnızca bu paketteki ve [S005_S006_S007_Repo_GroundTruth_Handoff.md](file:///Users/burakcoskun/Last%20Signal/S005_S006_S007_Repo_GroundTruth_Handoff.md) dosyasındaki doğrulanmış gerçeklerle otonom ajana verilecek tek parça, sıfır-halüsinasyonlu **`s005_s006_s007_master_execution_prompt.md`** belgesini üretecektir.

---

```markdown
You are a **Principal Unity 6 / C# Systems Architect & Prompt Engineer**.
Your task is to author a single, self-contained, zero-hallucination **Master Execution Prompt** (`s005_s006_s007_master_execution_prompt.md`) that an autonomous coding agent will execute end-to-end to implement **`S005` (Hybrid Combat Bridge), `S006` (5-Stage Mechanical Reload & QuickHands Parity), and `S007` (Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves)** for **Project: Last Signal** (`Phase P01 -> Gate G1`).

### INPUT SOURCE OF TRUTH (USE ONLY THIS + EXISTING REPO TRUTH)
Read and treat `/Users/burakcoskun/Last Signal/S005_S006_S007_Repo_GroundTruth_Handoff.md` as 100% authoritative ground truth.
You MAY also inspect ONLY `Docs/05_Production_Plan/sprints/S005_Hybrid_Combat_Bridge_Adapter.md`, `S006_Five_Stage_Mechanical_Reload.md`, and `S007_Dual_Raycast_Swarm_Grace_and_Ballistics.md` for behavioral intent — **NEVER copy their stale Section 11 test code or broken layer/assembly assumptions!**

### CRITICAL ARCHITECTURAL CONSTRAINTS TO ENFORCE IN THE OUTPUT PROMPT
1. **Assembly Firewall (`cz-s002-verify.py`):**
   - `LastSignal.CoopZombies.Runtime.asmdef` MUST NEVER reference `LastSignal.Runtime`, `LastSignal.MotionCore`, or `MotionCore.Vehicle.Core`, and MUST keep `LS_HAS_NGO` in `versionDefines`.
   - Never allow the raw substring `UnityEngine.Input.` anywhere (even in comments) in `CoopZombies/Runtime/*.cs`, `CoopZombies/Editor/*.cs`, or `CoopZombies/Bridge/*.cs`.
   - Concrete bridge implementations (`WeaponRuntimeAdapter`, optional `PlayerInputReader` adapter) MUST live in a new **`Assets/LastSignal/Scripts/CoopZombies/Bridge/LastSignal.CoopZombies.Bridge.asmdef`** referencing `LastSignal.CoopZombies.Domain`, `LastSignal.CoopZombies.Runtime`, `LastSignal.Runtime`, and `Unity.InputSystem`.
   - `CoopPlayerController` (`CoopZombies.Runtime`) depends ONLY on `ICoopWeaponDriver` (already created in `S004` at `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopWeaponDriver.cs`) and preserves safe fallback when no `PlayerInputReader` or `WeaponRuntimeAdapter` is attached in `CZ_Arena_AshCreek.unity`.
2. **Pure C# Domain & Test Isolation (`noEngineReferences: true`):**
   - `LastSignal.CoopZombies.Domain.asmdef` and `LastSignal.CoopZombies.Tests.asmdef` MUST remain `"noEngineReferences": true`.
   - `Tools/CzDomainVerify/CzDomainVerify.csproj` globs ALL `.cs` files under `Assets/LastSignal/Scripts/Tests/CoopZombies/**/*.cs` on `.NET 9`. Therefore:
     - Pure C# Domain tests (`S006` 5-stage reload state machine, tactical skip, M870 shell loading, QuickHands `0.60x`, `S007` deterministic `ShotId`-seeded 8-pellet spread, `WeaponBallisticsSpec` & `tr-TR`/`en-US` checksum invariance) go in `Assets/LastSignal/Scripts/Tests/CoopZombies/` using repo NUnit style (`public sealed class ...` WITHOUT `[TestFixture]`, `[Test]`, `Assert.That(...)`).
     - Unity `MonoBehaviour` / `Physics.RaycastNonAlloc` / PlayMode tests (`CoopWeaponBridgePlayModeTests.cs`, `CoopReloadAndSwarmGracePlayModeTests.cs`, `CoopBallisticsPlayModeTests.cs`) MUST go in a SEPARATE folder & assembly: **`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/LastSignal.CoopZombies.PlayModeTests.asmdef`** (`noEngineReferences: false`, `"optionalUnityReferences": ["TestAssemblies"]`, `"defineConstraints": ["UNITY_INCLUDE_TESTS"]`).
3. **Real Verified Repo Symbols & Layer Rules:**
   - Existing `ICoopWeaponDriver` contract (verbatim from `S004`) MUST NOT be broken (`ActiveWeaponId`, `IsReloading`, `CurrentReloadStage`, `EquipWeapon`, `TryFire`, `BeginOrResumeReload`, `InterruptReloadForAction`, `TryQuickMelee`, `CoopWeaponShotResult`, `CoopHitFeedbackTier`).
   - `CoopZombieAgent` / `CoopZombieHitbox` do NOT implement `LastSignal.IDamageable` — handle hit dispatch cleanly without creating illegal assembly cycles.
   - `ProjectSettings/TagManager.asset` ONLY has layers `0: Default`, `1: TransparentFX`, `2: Ignore Raycast`, `4: Water`, `5: UI`, `8: EnemyHitRegion`, `29: FirstPersonViewmodel`. NEVER reference nonexistent layers (`"ZombieHitbox"`, `"Environment"`, `"Interactable"`). Use `~(1 << 2) & ~(1 << 29)` as the default safe hit mask.
   - `BalanceCatalog.ComputeChecksum()` returns `CatalogChecksum` (64-char `.Hex`), uses `CultureInfo.InvariantCulture`, and MUST remain 100% locale-invariant (`tr-TR` == `en-US`) after adding `S007` `WeaponBallisticsSpec` data.
   - Only `WeaponDefinition_AssaultRifle.asset` exists in `Assets/LastSignal/Data/Combat/` — map all 7 `BalanceCatalog` weapons (`wpn_m9_9mm`, `wpn_357_revolver`, `wpn_compact_45`, `wpn_m870_pump`, `wpn_ar556_carbine`, `wpn_mk14_scout`, `wpn_arc_disruptor`) deterministically in code without requiring manual prefab/asset creation in the Unity Editor.
   - Fix the 4 `CS0618` `FindObjectsSortMode` deprecation warnings in `CoopZombieMatchController.cs` (lines 545 & 548) so `LastSignal.*` compiles with `0` warnings.
4. **Zero-Alloc & Determinism Mandates:**
   - `0 B/frame` steady-state GC in `Update()`, firing, reload ticking, and `CoopBallisticsResolver` (`Physics.RaycastNonAlloc` with pre-allocated `RaycastHit[]` buffer, entity-dedup array/bitset without per-shot heap allocations, pure C# `ShotId`-seeded PRNG instead of `UnityEngine.Random` for shotgun pellets).
   - No hand-crafted `.meta` files under `Assets/` — Unity `6000.5.0f1` generates them on `-batchmode` compile/test run.
   - Never delete `Temp/UnityLockfile`, never write XML/log files to repo root, and never run git mutations (`commit`, `merge`, `reset`, `checkout`, `clean`).

### OUTPUT STRUCTURE REQUIRED (MIRROR `s003_s004_g0_master_execution_prompt.md`)
Generate the complete Markdown prompt ready to save as `s005_s006_s007_master_execution_prompt.md` with these exact sections:
1. **Header & Verified Repo Baseline** (`2026-12-02`, Unity `6000.5.0f1`, `URP 17.5.0`, `.NET 9`, `124` scripts).
2. **SECTION 1 — Role, Exact Deliverables (`S005` + `S006` + `S007`), Minimal-Context Allowlist, and Strict Denylist**.
3. **SECTION 2 — Seven Non-Negotiable Architectural Guardrails & Verified Ground-Truth C# Symbol Dictionary** (explicitly contrasting stale `S005–S007.md` symbols vs real symbols).
4. **SECTION 3 — Exact File Creation / Edit Map & Authoritative C# Interface/Struct Contracts** (`MechanicalReloadStage`, `WeaponBallisticsSpec`, `BallisticHitResult`, `CoopBallisticsResolver`, `WeaponRuntimeAdapter`, `LastSignal.CoopZombies.Bridge.asmdef`, `LastSignal.CoopZombies.PlayModeTests.asmdef`).
5. **SECTION 4 — Sequential Execution Work Packages (`WP-01` through `WP-09`)** covering `S005` -> `S006` -> `S007` -> Pure C# tests -> PlayMode tests -> `Docs/06_Implementation_Records/` evidence & `00_MASTER_PLAN.md` sync.
6. **SECTION 5 — Multi-Bucket Verification Matrix (`REQ-GOV-001`)**:
   - **Bucket A:** `python3 Tools/cz-ci-run-all.py` (`PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `.NET 9` `30 + N` / `30 + N PASS`).
   - **Bucket B (Headless Unity `6000.5.0f1` `-batchmode` when `Temp/UnityLockfile` absent):** EditMode (`LastSignal.CoopZombies.Tests`) + PlayMode (`LastSignal.CoopZombies.PlayModeTests`) XML logs strictly inside `Docs/06_Implementation_Records/S005_S007_Evidence/` + `0` compile errors + `0` `LastSignal.*` warnings.
   - **Bucket B (Interactive Owner Playtest):** Explicitly segregated `OWNER_PENDING` visual smoke in `CZ_Arena_AshCreek.unity` (`0` pink pixels, manual feel of 5-stage reload, M870 shell fire-cancel, `0.45m` swarm grace, recoil/ADS).
7. **SECTION 6 — Red-Flags (Stop Conditions) & Mandatory Final Handoff Report Format**.

Be concrete, terse, and exact. Do not omit file paths, namespace names, `.asmdef` fields, or exact CLI verification commands.
```
