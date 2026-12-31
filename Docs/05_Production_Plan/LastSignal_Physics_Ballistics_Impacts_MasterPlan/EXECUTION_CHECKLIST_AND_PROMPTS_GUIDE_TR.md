# Last Signal — Fizik Tabanlı Balistik, Mermi İzleri & Mikro-Yıkım Uygulama Kılavuzu

Bu arşiv, *Last Signal* (`Unity 6000.5.0f1 / URP 17.5.0 Forward+ DBuffer Decal`) projesinde mermi ateşini **fizik tabanlı (yerçekimi, hava sürtünmesi, dar açıda sekme, ince yüzey delme, 8 pompalı saçmasının tamamını koruyan saçaklı darbe, 3D derinlik hisli DBuffer mermi delikleri, sıçrayan fiziksel kırıntılar, `Rigidbody` nesne itmesi ve kırılabilir lamba/kasa/cam/patlayıcı varil)** seviyesine taşımak için hazırlanmış **4 Faz / 8 Sprintlik** production paketidir.

---

## 1. Antigravity + Unity MCP Çalışma Kuralları

1. **Canlı Unity MCP Protokolü Tüm 8 Promptta Aktif:** Antigravity asla ikinci bir Unity `-batchmode` süreci başlatmaz; derleme, Console kontrolü, authoring menüsü çalıştırma ve tüm EditMode/PlayMode testlerini doğrudan bağlı Unity MCP üzerinden yürütür.
2. **Auto Refresh Koruması:** Sprint boyunca Unity'de **Edit → Preferences → Asset Pipeline → Auto Refresh** ayarını kapat, sprint sonunda aç.
3. **Her Sprint = Yeni Temiz Sohbet + Yalnızca 5–8 Dosya:** `01_ANTIGRAVITY_BALLISTICS_CONTEXT_INDEX.md` tablosundaki dosyaları ekle.
4. **Git Checkpoint Disiplini:**
   - Başlamadan önce: `git commit -m "chore(ballistics): checkpoint before physics ballistics pipeline"`
   - Faz 1 sonrası (`F1-S02`): `git commit -m "feat(ballistics): hybrid physics ballistics, multi-pellet capture, ricochet and penetration"`
   - Faz 2 sonrası (`F2-S04`): `git commit -m "feat(ballistics): URP DBuffer recessed bullet decals, shotgun clusters and edge guard"`
   - Faz 3 sonrası (`F3-S06`): `git commit -m "feat(ballistics): physical debris pool, surface audio/VFX and rigidbody momentum props"`
   - Faz 4 sonrası (`F4-S08`): `git commit -m "feat(ballistics): micro-destruction props and S057 4P co-op regression gate"`

---

## 2. Sıralı Uygulama & Görsel Doğrulama Listesi

### Phase 1 — Hibrit Fiziksel Balistik Çekirdeği (8 Saçma, Sekme & Delme)
- [ ] **F1-S01 (`prompts/F1_S01_Caliber_Specs_MultiPellet_EnvCapture_and_Ballistic_Physics_Domain.md`)**: 7 silahın kalibre/momentum/delme/sekme kataloğu (`WeaponImpactCaliberDomain`), 6 yüzey fiziği (`BallisticMaterialPhysicsDomain`) ve `CoopBallisticsResolver` içinde 8 pompalı saçmasının tamamını kaydeden `0 B/frame GC` `EnvironmentImpactResult[16]` tamponu.
- [ ] **F1-S02 (`prompts/F1_S02_Stepped_Ballistic_Flight_Ricochet_and_Material_Penetration_Runtime.md`)**: 96 slotlu `CoopBallisticProjectilePool` (yerçekimli/sürüklenmeli adımlı uçuş, dar açıda metal/beton **sekmesi**, ince ahşap/cam/sac **delip çıkışı** + arka çıkış deliği, `CoopBallisticsPlayModeTests` anlık zombi hasarı sözleşmesi korunarak).

### Phase 2 — URP DBuffer 3D Derinlikli Mermi İzleri & Pompalı Saçaklı Patlama
- [ ] **F2-S03 (`prompts/F2_S03_URP_DBuffer_Recessed_BulletImpact_Shader_and_Surface_Atlases.md`)**: `LastSignal/VFX/Ballistics/BulletImpactDBuffer` shader'ı (el fenerinde gerçek 3D çukur derinliği veren normal haritası + soğuyan sıcak kor `_HeatGlow`) ve 4 adet 512×512 prosedürel yüzey atlası (`Concrete`, `Metal`, `Wood`, `ShotgunBlast/ArcScorch`).
- [ ] **F2-S04 (`prompts/F2_S04_Unified_BulletImpact_DecalPool_Shotgun_Clustering_and_EdgeGuard.md`)**: `CoopBulletImpactDecalPool` (High 96 / Med 48 / Low 24), **4-köşe Köşe Taşma Koruması**, **M870 Pompalı yakın mesafe (`<4.5m`) saçaklı merkezi krater + uydu saçma kümesi**, sekme sıyrığı uzaması, aynı noktada 3+ isabette kümülatif sıva dökülmesi ve hareket eden prop'a yapışma.
  - *Görsel Kontrol:* M870 ile 2.5m'den duvara sık → tek bir büyük saçaklı parçalanma krateri + çevresinde dağınık delikler oluştuğunu; 12m'den sıkınca 8 ayrı yayılmış çukur olduğunu; el fenerini gezdirdiğinde çukurların 3D derinlik gölgesi verdiğini doğrula.

### Phase 3 — Fiziksel Kırıntı Havuzu, Yüzey Sesi/VFX & `Rigidbody` Nesne İtmesi
- [ ] **F3-S05 (`prompts/F3_S05_Physical_Impact_Debris_Pool_and_Surface_VfxAudio_Routing.md`)**: 64 slotlu `CoopImpactDebrisPool` (`Rigidbody`'siz zıplayan beton kırıntısı, uzun ahşap kıymığı, cam parçası, metal kıvılcım çubuğu) + mevcut `impactMetal/Wood/Mining/Generic` `.ogg` seslerinin yüzey tipine göre otomatik çalınması.
- [ ] **F3-S06 (`prompts/F3_S06_Ballistic_Rigidbody_Momentum_Props_and_Attached_Decals.md`)**: `CoopBallisticPhysicsProp` (uykuda bekleyen varil/kasa/koni/tüplerin kalibre momentumuyla `AddForceAtPosition` ile devrilmesi/savrulması ve üstündeki mermi izlerinin nesneyle birlikte dönmesi).

### Phase 4 — Kontrollü Mikro-Yıkım & 4 Oyunculu Co-op Regresyon Kapısı
- [ ] **F4-S07 (`prompts/F4_S07_MicroDestruction_Lamps_Crates_Glass_and_ExplosiveBarrels.md`)**: `CoopDestructibleProp` — 4 taktiksel mikro-yıkım tipi (vurulunca sönen/titreyen bunker lambası, parçalanan ahşap kasa, kırılan cam, ilk mermide 1.8s alev/duman fışkırtıp patlayan yakıt varili) + 4-byte Co-op senkron paketi.
- [ ] **F4-S08 (`prompts/F4_S08_Full_Coop_Ballistics_Stress_Benchmark_and_Signoff_Gate.md`)**: 4 oyuncu aynı anda M870 + MK14 + AR-556 + Arc-Disruptor ateşlerken `S057` stres ve regresyon kapısı (`0 B/frame GC`, `0` ekstra atış baytı, Metal/URP shader doğrulaması, tüm eski + yeni testler %100 yeşil).
