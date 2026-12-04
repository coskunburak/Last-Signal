---
doc_id: LS-S001-PRUNE
version: 3.0.0
date: 2026-12-02
status: ACTIVE_1_6GB_CORE / POLYGON_AT_S009
---

# `Assets/ThirdParty` (`1.6 GB`) Paket Envanteri ve `S009` POLYGON Planı

> **Durum (`2026-12-02`):** `Assets/ThirdParty/` toplam **`1.6 GB`** olup yalnızca Low-Poly POLYGON Co-op Zombies hattına uygun ses, animasyon, arayüz, VFX ve başlangıç low-poly modellerini içerir.

## 1. Aktif Paket Envanteri (`1.6 GB` — Ücretsiz / Low-Poly Çekirdek)

| Klasör (`Assets/ThirdParty/`) | Kullanım |
|---|---|
| `Audio/` (`NOX`, `FreeWeaponSFX_v1.1`, `ZombieHorrorPackageFree`, `Horror_Music_Pack`, `Kenney`) | Silah SFX, zombi korku, darbe & atmosfer (`ProductionAudio` için hazır) |
| `Animation/` | İnsansı hareket & `ZOMBİE ATTACK ANIMATION` klipleri |
| `UI/kenney_input-prompts_1.5/` | Prompt & Ping Wheel ikonları |
| `VFX/` (`BloodDecals`, `Free Blood VFX`) | Vuruş & uzuv koparma kan efektleri (`OpenFracture` uyumlu) |
| `Weapons/MRPoly/`, `Weapons/CrowbarLowPoly/` | Başlangıç low-poly silah & melee modelleri (`S002–S008`) |
| `Zombies/Zombie_Survival_AssetPack_LowPoly/` | Başlangıç low-poly zombi gövde varyantları (`S003–S008`) |

## 2. Planlı **Synty POLYGON** Entegrasyonu (`S009` — `G3` Sonrası)

Ücretli **Synty POLYGON** paketleri `S001–S008` boyunca satın alınmaz. `G3` Asset-Free Master Gate geçildikten sonra `S009` başında `Assets/ThirdParty/POLYGON/` altına import edilir ve [CoopPolygonThemeCatalog.cs](../../../Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPolygonThemeCatalog.cs) üzerinden kod değiştirmeden bağlanır.
