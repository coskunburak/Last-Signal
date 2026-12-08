# Phase Gate Receipt — `P01 -> G1` (1P Vertical Slice Sign-Off)

- **Build / Commit / Catalog Hash:** `refactor/hdrp-to-urp-full-migration` (`675cc795` + local `S017`/`S018` uncommitted workspace) · `BalanceCatalog.CreateDefaultV2().ComputeChecksum()` = `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb`
- **Paid POLYGON Policy (`ADR-012`):** `0` paid assets (`Asset-Free-First` 100% enforced across `S005–S018`)
- **Zorunlu Kabul Kriterleri:**
  - **Bucket A (Static Audits & `.NET 9`):** `cz-s001-verify.py` `PASS_STATIC_AUDIT` (`21` domain files, `0` issues) · `cz-s002-verify.py` `PASS_S002_STATIC_AUDIT` (`56` runtime + `12` editor files, `0` issues) · `CzDomainVerify` `.NET 9` **`147/147 PASS`** (`0` failed, `0` skipped) · `0` orphan `.meta` files.
  - **Bucket B (Unity `6000.5.0f1` Headless Builds & Tests):**
    - `CZ_Arena_AshCreek.unity` + S018 assets/audio validated with `0` errors, `0` `LastSignal.*` warnings, `0` missing script behaviours, `0` `Standard`/pink shaders.
    - EditMode (`LastSignal.CoopZombies.Tests`): **`147/147 PASS`**.
    - PlayMode Full (`LastSignal.CoopZombies.PlayModeTests`): **`93/93 PASS`** (`0` failed across all `P01` combat, reload, ballistics, viewmodel, melee, hitmarker, audio, VFX, Zombie AI, OpenFracture Crawler, 6 archetypes, fair horde, stations/perks/overclock/bleed, Supply Box & 5 Power-Up suites, incl. live 1P Wave 1–15 run on `CZ_Arena_AshCreek.unity`).
  - **Bucket C (Owner Interactive 1P Playtest):** `OWNER_PENDING` — live Editor Play Mode verification in `CZ_Arena_AshCreek.unity` required before human gate sign-off (`REQ-GOV-001`).
  - **Bucket D (Windows Standalone DX11/DX12 Profiler):** `DEFERRED_G4` to `S054`/`S064` per `ADR-012`.
- **Karar:** `READY_FOR_OWNER_SIGNOFF` *(Automated Bucket A `147/147` + Bucket B EditMode `147/147` + Bucket B PlayMode `93/93` PASS; awaiting Owner Bucket C playtest & signature to flip to `PASS`)*
- **Owner Onayı:** Burak Coşkun (`PENDING`)

---

## `G1_Gate_Verification_Checklist` (`S005–S018` Cumulative Coverage)

| Sprint | Gate Requirement | Empirical Automated Evidence (Bucket A / B) | Owner Live QA |
|---|---|---|---|
| `S005–S008` | Hybrid Combat Bridge, 5-Stage Reload, `0.45 m` Swarm Grace, MRPoly ViewModels & ADS | EditMode + `CoopWeaponBridgePlayModeTests`, `CoopReloadAndSwarmGracePlayModeTests`, `CoopBallisticsPlayModeTests`, `CoopViewModelAdsPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S009` | Quick-Melee (`V` / `CrowbarLowPoly`), Cone Sweep & Emergency Shove | `QuickMeleeAndStaminaDomainTests` + `CoopMeleePlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S010` | 4-Tier Dynamic Hitmarkers, Crosshair Bloom & Colorblind Palettes | `S010_*VerificationTests` + `CoopHitmarkerPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S011` | 5-Tier `ProductionAudio` & Priority Voice Bus | `S011_*VerificationTests` + `CoopAudioPriorityPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S012` | Zero-Alloc VFX, Casings, Tracers, Blood Decals & Reduced Gore | `S012_*VerificationTests` + `CoopVfxZeroAllocPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S013–S014` | Hybrid Zombie AI NavMesh, Barricades, `OpenFracture` Crawler (`0.85 m/s`) & Head-Pop (`+40 SP`) | `S013`/`S014` EditMode + `CoopZombieBridgePlayModeTests`, `CoopZombieAnimationAndBarricadePlayModeTests`, `CoopDismembermentCrawlerPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S015` | All 6 Infected Archetypes (`Shambler`, `Runner`, `Howler`, `ArmoredRiot`, `Stalker`, `SignalHusk`) | `S015_*VerificationTests` + `CoopSixArchetypesPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S016` | Fair Horde (`0.25s` Attack Token, Stranded Re-Queue, `8m`/Frustum Guard, Noise Decoy) | `S016_*VerificationTests` + `CoopZombieFairHordePlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S017` | Arena Stations, Power Grid, 6 Field Perks, Overclock T1–T3, 4 Ammo Mods, 50% Armor & `[H]` Bandage | `S017_*VerificationTests` + `CoopStationsAndPerksPlayModeTests` (`PASS` in `93/93`) | `OWNER_PENDING` |
| `S018` | Mystery Supply Box Relocation (`950 SP` refund, `5–8` uses), 5 Power-Up Pity Pool (`10k` roll, `0` OOB drops), Electric Fence Trap & 1P W1–15 Playthrough | `CoopPowerUpPityPoolTests` (`6`), `S018_*VerificationTests` (`4`) + `CoopSupplyBoxAndPowerUpsPlayModeTests` (`5/5 PASS` in `93/93`) | `OWNER_PENDING` |
