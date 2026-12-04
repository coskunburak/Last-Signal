---
doc_id: LS-S002-D001
version: 3.0.0
date: 2026-12-02
status: LOCKED_LOW_POLY_POLYGON_DEFERRED_TO_S009
---

# `D-001` Sanat Yönü Kilidi Karar Kağıdı — KİLİTLENDİ (`Low-Poly POLYGON`)

> **Sahip Kararı (`2026-12-02`):** Proje tek görsel dil olarak **`Low-Poly POLYGON (URP 17.5.0)`** sanat yönü üzerine kilitlendi.
> **Satın Alma Kapısı (`Asset-Free-First`):** Ücretli **Synty POLYGON** paketleri henüz alınmamıştır. **`S001–S008` arasında ek ücretli asset gerektirmeden tüm oynanış, Hibrit AI/Combat/Dismemberment, Unity NGO Co-op, Steam P2P ve gri-kutu arenalar tamamlanır; POLYGON paketleri yalnızca `G3` Asset-Free Master Gate sonrasında `S009` başında satın alınır.**
> **Bağlı Rehber:** [01_LowPoly_POLYGON_Art_Guide.md](../../04_Art_and_Audio/01_LowPoly_POLYGON_Art_Guide.md) (`REQ-ART-001`, `REQ-ART-002`).

## 1. Karar & Mimari Özeti

| Karar Alanı | Sonuç | Uygulama Durumu |
|---|---|---|
| **Seçilen Sanat Dili** | **Low-Poly POLYGON (`URP 17.5.0`)** | **`LOCKED`** (`CoopPolygonThemeCatalog` zero-code prefab swap hazır) |
| **Satın Alma Zamanlaması** | **`S009` (`G3` Master Gate sonrası)** | `S001–S008` sıfır ek ücretli asset ile çalışır |
| **Ücretsiz / Low-Poly Çekirdek (`1.6 GB`)** | `Audio`, `Animation`, `UI/kenney_input-prompts_1.5`, `VFX`, `Weapons/MRPoly`, `Weapons/CrowbarLowPoly`, `Zombies/Zombie_Survival_AssetPack_LowPoly` | **Aktif** (`S002–S008` boyunca kullanılır) |

## 2. Sıfır-Kod POLYGON Prefab Swap Sözleşmesi

* `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` içindeki `ShamblerPrefab`..`SignalHuskPrefab`, `BarricadePlankPrefab`, `SupplyBoxPrefab`, `PowerGeneratorPrefab`, `OverclockBenchPrefab`, `PerkMachinePrefab`, `WallBuyFramePrefab`, `ExfilRadioPrefab` ve `WeaponViewModels[]` alanları `S009`’da kod yazmadan doldurulur.
* Renk standardı: Soğuk taktiksel gece paleti (`#252B2F`, `#3F464B`, `#D99B26` amber, `#38BDF8` güç cyan).
