# Project: Last Signal (v3.0 — Co-op Tactical Round-Based Zombie Survival)

<div align="center">

![Unity 6](https://img.shields.io/badge/Unity-6000.5.0f1-black?logo=unity&logoColor=white)
![Pipeline](https://img.shields.io/badge/Render_Pipeline-URP_17.5.0-orange?logo=unity)
![Art](https://img.shields.io/badge/Art_Style-Low--Poly_POLYGON_(D--001_Locked)-teal)
![Netcode](https://img.shields.io/badge/Netcode-Unity_NGO_2.x_(D--002_Locked)-blue)
![Mode](https://img.shields.io/badge/Mode-1--4P_Co--op_Round--Based_Zombies-crimson)
![Plan](https://img.shields.io/badge/Plan-v3.0_Asset--Free--First_(S001--S012)-green)

**1–4 Oyunculu Co-op Taktiksel Dalga Tabanlı Zombi Hayatta Kalma Oyunu (*CoD: Black Ops Zombies* Ritim ve Sistem Derinliğiyle — Varlık Bağımsız Çekirdekten Tam POLYGON Üretimine).**

[Genel Bakış](#-genel-bakış) •
[v3.0 Durum](#-v30-üretim-durumu-2026-12-02) •
[Mimari](#-hibrit-mimari-ve-co-op-topolojisi) •
[Oynanış](#-temel-oynanış-sistemleri) •
[Yol Haritası](#-asset-free-first-yol-haritası-s001s012) •
[Dokümantasyon](#-üretim-dokümantasyonu-v30)

</div>

---

## 📖 Genel Bakış

**Project: Last Signal**, klasik dalga tabanlı eşli zombi nişancı oyunlarının (*CoD: Black Ops Zombies* bölge kapısı, Wall Buy, Mystery Supply Box, Jeneratör Güç Ağı, Field Perk makineleri ve Signal Overclock/Pack-a-Punch) yüksek tempolu akışını; pencere barikatı onarımı, 5 aşamalı mekanik şarjör değişimi, **`OpenFracture` fiziksel uzuv koparma** (kafa patlatma & bacak koparıp *Crawler* bırakma taktiği), Downed/Revive gerilimi ve **Sinyal Röle Görevi + Dalga 15+ Exfil Kuşatması** ile birleştirir.

Unity **`6000.5.0f1` + URP `17.5.0`** ve **New Input System (`activeInputHandler: 1`)** üzerinde **Pure C# Domain (`noEngineReferences: true`) + Ayrıştırılmış Modüler Runtime** mimarisiyle geliştirilir.

---

## 📊 v3.0 Üretim Durumu (`2026-12-02`)

| Katman | Gerçek Durum | Özet |
|---|---|---|
| **Varlık Ayak İzi (`Assets/`)** | **`1.7 GB`** (`Assets/LastSignal`: `43 MB` · `Assets/ThirdParty`: `1.6 GB`) | Yalnızca ses, animasyon, Kenney UI, VFX, `MRPoly`, `CrowbarLowPoly` ve low-poly zombi starter paketleri içerir. |
| **Modüler Combat / AI / Gore (`LastSignal.Runtime`)** | **Hazır & Ayrıştırılmış (`91` URP `17.5.0` C# betiği, `10` klasör)** | `ZombieController`, `ZombieHealth`, `ZombieDismemberment` (`OpenFracture`), `ZombieLocalizedWounds`, `WeaponController` (5-aşama reload), `MeleeAttackResolver`, `FirstPersonWeaponGrip`/`CharacterWeaponRig`, `ProductionAudio`, `GameplayNoiseSystem`, `RenderPipelineAdapter`. |
| **Pure C# Co-op Domain (`noEngineReferences: true`)** | **Uygulandı & Çevrimdışı Yeşil (`9` betik, `25/25 PASS`)** | `BalanceCatalog`, `WaveDirectorDomain`, `CoopEconomyEscrow`, `CoopWeaponLoadout` (2-slot), `CoopSupplyBoxService`, `LagCompensationBuffer` (`<=200ms`), `CoopSnapshotCodec` (`531B`), `MetaProfileStore`. |
| **Playable Arena & Runtime (`LastSignal.CoopZombies`)** | **Uygulandı (`9` Runtime + `2` Editor, Statik Audit PASS)** | `CZ_Arena_AshCreek` üreticisi, `CoopZombieMatchController`, `CoopPlayerController`, `CoopZombieAgent`, `CoopInteractables`, `CoopZombiesHud`, `CoopPolygonThemeCatalog`. Unity Editor PlayMode / TestRunner sahip onayı bekleniyor (`G0`). |
| **Kilitli Kararlar (`D-001` & `D-002`)** | **`D-001`: Low-Poly POLYGON · `D-002`: Unity NGO `2.x`** | **Asset-Free-First:** Ücretli POLYGON paketleri **`S009` (`G3` Master Gate sonrası)** satın alınır; `S001–S008` sıfır ek ücretli asset ile tamamlanır. |

---

## 🏛 Hibrit Mimari ve Co-op Topolojisi

```mermaid
flowchart LR
    Domain["LastSignal.CoopZombies.Domain (9 C#, Zero UnityEngine)<br/>WaveDirector, CoopEconomyEscrow, 2-Slot Loadout, LagComp, SnapshotCodec"]
    RuntimeCZ["LastSignal.CoopZombies.Runtime (9 C#)<br/>MatchController, Player, Agent, Interactables, HUD, ThemeCatalog, NGO Adapter"]
    CombatRT["LastSignal.Runtime (91 Modüler URP C#)<br/>WeaponController, ZombieAI, OpenFracture Dismemberment, Wounds, ProductionAudio, ArmIK"]
    Theme["CoopPolygonThemeCatalog (S009+)<br/>Sıfır-Kod Low-Poly POLYGON Prefab Swap"]

    Domain --> RuntimeCZ
    RuntimeCZ -->|"S003–S004 Köprü Adaptörleri"| CombatRT
    Theme -.->|"G3 Sonrası Prefab Değişimi"| RuntimeCZ
```

---

## 🕹 Temel Oynanış Sistemleri

1. **Klasik 2-Slot Silah & Savaş (`BL-CZ-WPN`):** Başlangıç `M9 Tact-9mm` ile başla; 7 menzilli + *Arc-Relay Disruptor* Wonder Silah + `CrowbarLowPoly` melee. 5 aşamalı şarjör, kafa/uzuv hasarı, *Signal Overclock Tier I–III* ve 4 elemental *Ammo Mod*.
2. **Dalga Direktörü & 6 Zombi Arketipi (`BL-CZ-AI`):** 1–4 oyuncu dinamik ölçekleme (kare koruma tavanı `40` aktif zombi); `Shambler`, `Runner`, `Howler`, `ArmoredRiot`, her 5. dalgada *Blackout + `Stalker`*, dalga 10/15/20’de `SignalHusk` boss.
3. **Arena Ekonomisi & Etkileşim (`BL-CZ-ECO`):** Maç içi `Signal Points (SP)` + `Salvage`, Pencere Barikatı onarımı (`+15 SP`, dalga başı `150 SP` tavan), Bölge Kapıları, Ana Jeneratör (`1500 SP`), Supply Drop Box (`950 SP`), 6 Field Perk ve 5 Power-Up düşüşü.
4. **Röle Görevi & Exfil:** Güç aç → 3 Sinyal Rölesini hizala → Dalga 15+’da **90 sn Exfil Kuşatması** veya **Sonsuz Mod**.

---

## 🗓 Asset-Free-First Yol Haritası (`S001–S012`)

Tam 3–6 aylık plan (**7 Faz · 12 Sprint · 120 Günlük Kart**): [00_MASTER_PLAN.md](Docs/05_Production_Plan/00_MASTER_PLAN.md)

* **`S001–S002` (`P00` · `0` Ek Asset):** Pure C# Domain, modüler mimari sınırları, `D-001`/`D-002` kilidi, oynanabilir `CZ_Arena_AshCreek` (`G0`).
* **`S003–S004` (`P01` · `0` Ek Asset):** Combat/Reload/Audio + tam Zombie AI/`OpenFracture`/6 Arketip/Perk/Overclock entegrasyonu (`G1`).
* **`S005–S006` (`P02` · `0` Ek Asset):** Unity NGO `2.x` 1–4P Co-op, CSP, LagComp (`<=200ms`), `<=80 KB/s`, Downed/Revive & Disconnect dayanıklılığı (`G2`).
* **`S007–S008` (`P03` · `0` Ek Asset):** Relay Quest, Exfil/Endless, Blackout, Ping Wheel, Steam P2P, Atomic `MetaProfileStore`, Tam Menüler, Arena 1–2 Graybox + Dengeleme → **`G3` Asset-Free Master Gate (POLYGON Satın Alma Kapısı)**
* **`S009–S010` (`P04` · `POLYGON`):** POLYGON import, `CoopPolygonThemeCatalog` swap, 3 final harita, URP gece ışığı, Reduced Gore & 60 FPS pass (`G4`).
* **`S011–S012` (`P05–P06`):** 12+ silah, Secret Easter Egg, TR/EN, 15–30P Playtest & 2 saat Soak (`G5`) → Steam Mağaza & Launch (`G6`).

---

## 📚 Üretim Dokümantasyonu (`Docs/` Tek Çatı)

| Bölüm | Ana Giriş | Kapsam |
|---|---|---|
| **Master GDD (`v3.0`) & Portal** | [**Docs/00_MASTER_GDD.md**](Docs/00_MASTER_GDD.md) · [Docs/00_README.md](Docs/00_README.md) · [MASTER_REFERENCE.md](Docs/07_Templates_and_Exports/MASTER_REFERENCE.md) | 16 bölümlü kapsamlı oyun tasarım kitabı, dokümantasyon portalı ve birleşik referans |
| **Yönetişim & Tasarım (`01–02`)** | [Kararlar & Kapsam](Docs/01_Governance_and_Vision/01_Decisions_and_Scope.md) · [Denge Kataloğu (`BL-CZ-*`)](Docs/02_Game_Design/14_Balance_Catalog_BL_CZ.md) | `ADR-001..012`, 14 Oyun Tasarımı bölümü, denge tabloları |
| **Teknik Mimari & Varlık (`03`)** | [Sistem Mimarisi](Docs/03_Technical_Architecture/01_System_Architecture_Overview.md) · [Asset Hierarchy](Docs/03_Technical_Architecture/06_Asset_Hierarchy.md) · [Third-Party Layout](Docs/03_Technical_Architecture/07_ThirdParty_Package_Layout.md) | `118` betik, Unity NGO `2.x`, `MetaProfileStore`, `1.6 GB` `ThirdParty` düzeni |
| **Sanat & Ses (`04`)** | [Low-Poly POLYGON Kılavuzu](Docs/04_Art_and_Audio/01_LowPoly_POLYGON_Art_Guide.md) · [Varlık Kuralları](Docs/04_Art_and_Audio/02_Asset_Acceptance_Rules.md) | `D-001` Low-Poly POLYGON, soğuk gece paleti, `S009` swap sözleşmesi |
| **12-Sprint Üretim Planı (`05`)** | [00_MASTER_PLAN.md](Docs/05_Production_Plan/00_MASTER_PLAN.md) · [01_DAY_INDEX.md](Docs/05_Production_Plan/01_DAY_INDEX.md) | 7 Faz / 12 Sprint / `D001–D120` Günlük Kart, `G0–G6` Kapıları |
| **Aktif Handoff (`06`)** | [S002 Owner Handoff](Docs/06_Implementation_Records/S002_Lock_and_Arena/04_S002_Owner_Handoff.md) · [G0 Kontrol Listesi](Docs/06_Implementation_Records/S002_Lock_and_Arena/03_G0_Gate_Checklist.md) | Unity Editor doğrulama ve `S003` geçiş adımları |

---

## 🚀 Geliştirici Doğrulama Komutları

```bash
cd '/Users/burakcoskun/Last Signal'
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
```

*Unity Editor içinde:* `Window > General > Test Runner > EditMode > LastSignal.CoopZombies.Tests` ve `Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)`.

---

<sub>Project: Last Signal v3.0 © 2026 — Lead Systems Architect & Developer: Burak Coşkun.</sub>
