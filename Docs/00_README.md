# Project: Last Signal — Production Documentation Portal (`v4.0.0`)

**December 2, 2026 · Production English Edition · 1–4 Player Co-op Tactical Round-Based Zombie Survival (*CoD: Black Ops Zombies* Architecture) · Unity `6000.5.0f1` + `URP 17.5.0` · New Input System ONLY (`activeInputHandler: 1`) · Unity NGO `2.x` + Steam P2P**

This directory consolidates the complete, production-grade design, technical architecture, art/audio pipeline, **7-Phase / 72-Micro-Sprint (`S001–S072`) / 144-Day (`3–6 Month`)** execution plan, empirical implementation records, and operational templates for **Project: Last Signal**.

---

## Quick Start (Recommended Reading Order)

1. **Master Design Constitution (16 Chapters):** [**00_MASTER_GDD.md**](00_MASTER_GDD.md) — Complete unified systems, formulas, weapon/archetype/map blueprints, netcode, and KPIs
2. **Governance, ADRs & Technical Architecture:**
   - [01 — Decisions & Scope (`ADR-001..012`, `D-001..D-008`)](01_Governance_and_Vision/01_Decisions_and_Scope.md)
   - [01 — System Architecture (`118` Active Scripts)](03_Technical_Architecture/01_System_Architecture_Overview.md)
   - [03 — Co-op Netcode Architecture (`Unity NGO 2.x`, `531B`, `<=200ms`)](03_Technical_Architecture/03_Coop_Netcode_Architecture.md)
3. **Production Master Plan (`7` Phases · `72` Sprints · `144` Days · Asset-Free-First):**
   - [00 — Production Master Plan](05_Production_Plan/00_MASTER_PLAN.md)
   - [01 — Complete 72-Sprint & 144-Day Index](05_Production_Plan/01_SPRINT_INDEX.md)
   - [04 — QA Strategy & 4-Bucket Pyramid](05_Production_Plan/04_QA_Strategy_and_Gates.md)
4. **Active Execution Pointer (`S002 -> S003` Gate `G0` Closure):**
   - [04 — S002 Owner Handoff](06_Implementation_Records/S002_Lock_and_Arena/04_S002_Owner_Handoff.md)
   - [S003 — G0 Unity Editor Sign-Off & URP Baseline](05_Production_Plan/sprints/S003_G0_Editor_Signoff_and_URP_Baseline.md)
5. **Art Direction & POLYGON Firewall (`S043` Post-`G3` Unlock):**
   - [01 — Low-Poly POLYGON Art Guide (`D-001`)](04_Art_and_Audio/01_LowPoly_POLYGON_Art_Guide.md)
6. **Single-File Unified Reference Export:** [MASTER_REFERENCE.md](07_Templates_and_Exports/MASTER_REFERENCE.md)

---

## Verified Repository Snapshot (`2026-12-02`)

| Layer | Verified Empirical State (`REQ-GOV-001`) |
|---|---|
| **Active Codebase (`118` Scripts)** | `9` Pure C# Domain (`noEngineReferences: true`) + `9` Co-op Runtime + `2` Co-op Editor + `7` Test Fixtures (`25` unit tests) + `91` Modular `LastSignal.Runtime` (`URP 17.5.0`) |
| **Asset Footprint (`Assets/`)** | `1.7 GB` (`Assets/LastSignal`: `43 MB` · `Assets/ThirdParty`: `1.6 GB` free/low-poly core; `0` paid POLYGON pre-`G3`) |
| **Locked Decisions** | **`D-001`:** Low-Poly POLYGON (purchase locked until **`G3` → `S043`**) · **`D-002`:** Unity NGO `2.x` + Steam P2P (`LS_HAS_NGO`) |
| **Verified Offline Audits (Bucket A)** | `.NET 9` `CzDomainVerify` **`25/25 PASS`** · `cz-s001` & `cz-s002` static audits **`PASS`** · Unity Editor `CZ_Arena_AshCreek` pending Owner `G0` sign-off (`S003`) |

---

## Complete Directory Map (`01_` – `07_`)

### `01_Governance_and_Vision/` — Governance, Vision & Standards (`6` Specs)
- [01 — Decisions & Scope (`ADR-001..012`, `D-001..D-008`)](01_Governance_and_Vision/01_Decisions_and_Scope.md)
- [02 — Vision & Core Gameplay Loops](01_Governance_and_Vision/02_Vision_and_Game_Loops.md)
- [03 — Master Requirements Traceability (`REQ-*` → `S001–S072`)](01_Governance_and_Vision/03_Requirements_Traceability.md)
- [04 — Engineering Glossary & Coding Standards](01_Governance_and_Vision/04_Glossary_and_Standards.md)
- [05 — Knowledge Base & AI Context Guide](01_Governance_and_Vision/05_Knowledge_Base_Guide.md)
- [06 — Autonomous Agent Execution Runbook](01_Governance_and_Vision/06_Agent_Execution_Runbook.md)

### `02_Game_Design/` — Systems Design & Master Balance (`14` Deep Specs)
- [01 — Input & Kiting Movement](02_Game_Design/01_Input_and_Kiting_Movement.md) · [02 — Arena Interactables](02_Game_Design/02_Arena_Interactables.md)
- [03 — 2-Slot Loadout & Equipment](02_Game_Design/03_Weapon_Loadout_and_Equipment.md) · [04 — Arena Economy & Power-Ups](02_Game_Design/04_Arena_Economy_and_PowerUps.md)
- [05 — Health, Armor & `45s` Downed/Revive](02_Game_Design/05_Health_Armor_and_Revive.md) · [06 — Combat, 5-Stage Reload, Arsenal & Dismemberment](02_Game_Design/06_Combat_Weapons_and_Dismemberment.md)
- [07 — Zombie AI & 6 Infected Archetypes](02_Game_Design/07_Zombie_AI_and_Archetypes.md) · [08 — Wave Director & Pacing Math](02_Game_Design/08_Wave_Director_and_Pacing.md)
- [09 — Arena Maps & 3-Map Topology](02_Game_Design/09_Arena_Maps_and_Topology.md) · [10 — Barricades, Power Grid & 6 Field Perks](02_Game_Design/10_Barricades_Power_and_Perks.md)
- [11 — Cold Tactical Night Atmosphere & Lighting](02_Game_Design/11_Night_Atmosphere_and_Lighting.md) · [12 — Guided Relay Quest, Exfil & Secret Easter Egg](02_Game_Design/12_Relay_Quest_Exfil_and_EasterEgg.md)
- [13 — Co-op UI, HUD, Ping Wheel, Steam Lobby & Accessibility](02_Game_Design/13_UI_HUD_Lobby_and_Accessibility.md) · [14 — Master Balance Catalog (`BL-CZ-*`)](02_Game_Design/14_Balance_Catalog_BL_CZ.md)

### `03_Technical_Architecture/` — Architecture, Netcode & Operations (`7` Specs)
- [01 — System Architecture Overview (`118` Scripts)](03_Technical_Architecture/01_System_Architecture_Overview.md) · [02 — Data Identifiers & Host Commands](03_Technical_Architecture/02_Data_Identifiers_and_Commands.md)
- [03 — Co-op Netcode Architecture (`Unity NGO 2.x`)](03_Technical_Architecture/03_Coop_Netcode_Architecture.md) · [04 — Atomic `MetaProfileStore` Persistence](03_Technical_Architecture/04_Meta_Profile_and_Persistence.md)
- [05 — Performance Budgets & Build Ops](03_Technical_Architecture/05_Performance_and_Build_Ops.md) · [06 — Asset Hierarchy](03_Technical_Architecture/06_Asset_Hierarchy.md) · [07 — Third-Party Package Layout](03_Technical_Architecture/07_ThirdParty_Package_Layout.md)

### `04_Art_and_Audio/` — Low-Poly POLYGON Art, Acceptance & Audio/VFX (`3` Specs)
- [01 — Low-Poly POLYGON Art Guide (`D-001`)](04_Art_and_Audio/01_LowPoly_POLYGON_Art_Guide.md)
- [02 — Prefab & Asset Acceptance Rules](04_Art_and_Audio/02_Asset_Acceptance_Rules.md)
- [03 — `ProductionAudio` Priority Voice Bus & VFX Pipeline](04_Art_and_Audio/03_Art_Audio_VFX_Pipeline.md)

### `05_Production_Plan/` — 7 Phases · 72 Production Sprints (`S001–S072`) · 144 Days
- [00 — Production Master Plan](05_Production_Plan/00_MASTER_PLAN.md) · [01 — 72-Sprint & 144-Day Index](05_Production_Plan/01_SPRINT_INDEX.md)
- [02 — 3–6 Month Roadmap Summary](05_Production_Plan/02_Roadmap_Summary.md) · [03 — `G3` Asset-Free Master & `G5` Demo](05_Production_Plan/03_Milestones_and_Playtest.md) · [04 — QA Strategy & 4-Bucket Pyramid](05_Production_Plan/04_QA_Strategy_and_Gates.md)
- Subfolders: `management/` (`01–07`) · `phases/` (`P00–P06`) · `sprints/` (**`S001–S072` — 72 × `329`-line English Production Blueprints**)

### `06_Implementation_Records/` — Verified Sprint & Gate Evidence (Preserved Intact)
- `S001_Foundation/` · `S002_Lock_and_Arena/` · `URP_Baseline/` (`urp_pipeline_baseline.json`, `urp_verification_audit.json`)

### `07_Templates_and_Exports/` — Exports, Manifest, QA Audit & 11 Operational Templates
- [MASTER_REFERENCE.md](07_Templates_and_Exports/MASTER_REFERENCE.md) · [MANIFEST.md](07_Templates_and_Exports/MANIFEST.md) · [PACKAGE_QA.md](07_Templates_and_Exports/PACKAGE_QA.md) · `templates/01..11`
