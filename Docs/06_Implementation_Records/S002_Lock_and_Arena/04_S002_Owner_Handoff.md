---
doc_id: LS-S002-HANDOFF
version: 3.0.0
date: 2026-12-02
status: READY_FOR_OWNER_UNITY_SIGNOFF
---

# S002 Owner Handoff — `G0` Kabulü ve `S003` Hazırlığı

Bu belge `S002` (`P00`) sprintinin mevcut durumunu ve Unity Editor içinde yapılacak son doğrulama adımlarını özetler. (Ücretli POLYGON paketi gerekmez; tüm `S001–S008` adımları mevcut ücretsiz/low-poly varlıklarla yürütülür.)

## 1. Unity Editor İçinde Yapılacaklar (`G0` Kapanışı)

1. **Derleme Kontrolü:** Unity `6000.5.0f1` Editor penceresine odaklanıp script yeniden derlemesinin tamamlanmasını bekle; **Console**’da `0` kırmızı hata (`Compile Error`) olduğunu doğrula.
2. **EditMode Testleri:** `Window > General > Test Runner > EditMode` açıp **`LastSignal.CoopZombies.Tests`** (`25` test) suite’ini **Run Selected** ile çalıştır ve `25/25 Pass` gör.
3. **Oynanabilir Arenayı Oluştur & Dene:**
   * Menü çubuğundan **`Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)`** seç ([CZ_Arena_AshCreek.unity](../../../Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity) ve `CoopPolygonThemeCatalog.asset` üretilir).
   * **Play**’e bas: `WASD` yürüme, `Sol Tık` ateş, `R` reload, `1/2` veya `Q` silah değiştirme, `E` ile **Wall Buy / Mystery Supply Box (950 SP) / Barricade Onarım / Bölge Kapısı / Güç Jeneratörü / Perk / Overclock / Exfil Radyo** etkileşimlerini ve canlı `CoopZombiesHud` değerlerini kontrol et.
4. *(İsteğe bağlı — `S002` Spike Sahneleri)*: `Last Signal > Coop Zombies > Netcode Spike` ve `Art Benchmark` sahneleri de istenirse Test/Validation için kullanılabilir.

## 2. `G0` Sonrası Sıradaki Adım (`S003`)

`G0` yeşile döndüğünde **`com.unity.netcode.gameobjects`** kurulumu **`S005`** başında da yapılabilir; sıradaki uygulama sprinti **`S003` — Hibrit Silah, 5-Aşama Reload, Melee & Ses Köprüsü**’dür ([S003.md](../../05_Production_Plan/sprints/S003_Combat_Reload_and_Audio_Bridge.md)).
