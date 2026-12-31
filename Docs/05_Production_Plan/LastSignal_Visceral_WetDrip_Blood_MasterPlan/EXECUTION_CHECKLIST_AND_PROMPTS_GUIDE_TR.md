# Last Signal — Islak, Balistik ve Duvara Yapışıp Akan Kan Sistemi Uygulama Kılavuzu

Bu arşiv, *Last Signal* (`Unity 6000.5.0f1 / URP 17.5.0 Forward+ DBuffer Decal`) projesindeki kan ve gore sistemini **parlak mat sticker görünümünden çıkarıp; koyu ıslak bordo, el fenerinde cam gibi parlayan, duvarda yerçekimiyle aşağı akan, havada fışkırıp çarptığı yere yapışan ve yaralı/sürünen zombilerden sürekli iz bırakan** production seviyesine taşımak için hazırlanmış **5 Faz / 7 Sprintlik** tam uygulama paketidir.

---

## 1. Antigravity + Unity MCP Çalışma Protokolü

1. **Unity MCP Server Açık ve Bağlı:** Her 7 sprint promptunun en üstüne `UNITY MCP EXECUTION PROTOCOL (LIVE EDITOR CONNECTED)` gömüldü. Antigravity asla ikinci bir Unity `-batchmode` süreci açmaz; derleme, Console kontrolü, authoring menüsü çalıştırma ve EditMode/PlayMode testlerinin tamamını doğrudan canlı MCP araçlarıyla yürütür.
2. **Domain Reload Koruması:** Sprint boyunca Unity'de **Edit → Preferences → Asset Pipeline → Auto Refresh** ayarını kapalı tut; sprint sonunda ajan tek seferde Refresh + Compile + Test çalıştırır.
3. **Her Sprint = Yeni Temiz Sohbet + Sadece 6–8 Dosya:** `01_ANTIGRAVITY_BLOOD_CONTEXT_INDEX.md` tablosundaki dosyaları ekle, diğer sistemleri açtırma.
4. **Git Checkpoint Disiplini:**
   - Başlamadan önce: `git commit -m "chore(gore): checkpoint before wet-drip blood pipeline"`
   - Faz 1 sonrası (`B1-S02`): `git commit -m "feat(gore): URP DBuffer wet-drip blood shader and wall-drip sub-pool"`
   - Faz 2 sonrası (`B2-S04`): `git commit -m "feat(gore): zero-GC ballistic blood trajectory and surface impact bridge"`
   - Faz 3 sonrası (`B3-S05`): `git commit -m "feat(gore): wounded zombie bleed trails and crawler drag streaks"`
   - Faz 4 sonrası (`B4-S06`): `git commit -m "feat(gore): unified 120-slot blood decal pool and quality-tier persistence"`
   - Faz 5 sonrası (`B5-S07`): `git commit -m "test(gore): S056 4P co-op wet-drip blood regression gate"`

---

## 2. Sıralı Sprint Kontrol Listesi & Görsel Doğrulama

### Phase 1 — URP DBuffer Islak + Akan Kan Shader'ı & Koyu Bordo Palet
- [ ] **B1-S01 (`prompts/B1_S01_URP_DBuffer_WetDrip_Blood_Decal_Shader_and_Atlas.md`)**: `LastSignal/VFX/Blood/WetDripDecal` URP 17.5 DBuffer shader'ı (Albedo + Meniscus Normal + Smoothness `0.92→0.24` kuruma eğrisi + G-kanalı dikey akış), 512×512 prosedürel 2-kanallı Wall-Drip atlas üretici ve `LP_BloodDecal_Splatter.mat` matlık hatasının (`_Smoothness: 0`) giderilmesi.
- [ ] **B1-S02 (`prompts/B1_S02_WallDrip_SubPool_and_Drying_Coagulation_Runtime.md`)**: `BloodDripAndCoagulationDomain.cs` + `CoopExpandingBloodDecalPool` içine 24 slotlu ön-ısıtmalı `WallDrip` havuzu (her slota özel materyal ile 0-GC bağımsız aşağı akış & kuruma + duvar dibinde otomatik damla birikintisi).
  - *Görsel Kontrol:* Duvar önünde bir zombi vur → koyu ıslak bordo lekenin duvara yapışıp 2–3 saniyede aşağı ince şeritler halinde aktığını, el feneri gezdirince cam gibi parladığını ve 15+ saniye sonra koyulaşıp matlaştığını doğrula.

### Phase 2 — 0-GC Balistik Fışkırma & Yüzey Yapışma Köprüsü
- [ ] **B2-S03 (`prompts/B2_S03_Ballistic_Blood_Trajectory_Domain_and_Surface_Impact_Bridge.md`)**: `BallisticBloodSplatterDomain.cs` (2 segmentli yerçekimli parabolik yay + açılı uzama/shear + gecikmeli varış `t_impact`) + 64 slotlu 0-GC gecikmeli çarpma kuyruğu + havada boş decal bırakma hatasının kapatılması.
- [ ] **B2-S04 (`prompts/B2_S04_Arterial_Spurt_and_VfxBurst_Ballistic_Coupling.md`)**: `CoopArterialSprayPool`, `CoopVfxPoolManager`, `CoopOrganicDismembermentController`, `CoopExplosiveGoreOrchestrator` ve `CoopVisceralGoreController` sistemlerinin balistik çarpma kuyruğuna bağlanması.
  - *Görsel Kontrol:* Pompalı (M870) ile duvara/kolona yakın bir zombiye ateş et → havada fışkıran kan jetlerinin duvara ve zemine tam çarpma anında açılı şeritler ve akan izler bıraktığını doğrula.

### Phase 3 — Yaralı Zombi Kanaması & Sürünen (Crawler) Sürüklenme İzi
- [ ] **B3-S05 (`prompts/B3_S05_Zombie_Bleed_and_Crawler_Drag_Trail_System.md`)**: `ZombieBleedTrailDomain.cs` + 36 slotlu `BleedTrail` havuzu + `CoopZombieBleedTrailEmitter` (Host + Remote `ApplyRemoteSnapshot` uyumlu) + ölüm sonrası yavaşça büyüyen parlak kan gölü.
  - *Görsel Kontrol:* Zombinin bacağını kopar veya %50 canın altına indir → koridorda yürüdükçe/süründükçe arkasından ıslak kan damlası ve koyu sürüklenme izi bıraktığını doğrula.

### Phase 4 — Tek Birleşik 120-Slotlu Havuz, Uzun Kalıcılık & Kalite Kademeleri
- [ ] **B4-S06 (`prompts/B4_S06_Unified_Blood_Pool_Persistence_and_Quality_Tier_Scaling.md`)**: `CoopGoreVfxPool`'un ayrı 24 decal havuzunun `CoopExpandingBloodDecalPool`'a yönlendirilmesi, `High` (96–120 slot, 45s+15s) / `Medium` (60 slot, 30s+10s) / `Low` (24 slot, 15s+5s) / `ReducedGore` (0) ölçeklemesi.

### Phase 5 — 4 Oyunculu Co-op Sıfır Ağ Yükü & Final Regresyon Kapısı
- [ ] **B5-S07 (`prompts/B5_S07_Coop_Blood_Parity_Stress_Benchmark_and_Final_Signoff_Gate.md`)**: 40 zombi + 4 oyuncu eşzamanlı stres testi (`S056`), 0 ekstra ağ baytı, `0 B/frame GC`, Metal/D3D11 shader kontrolü ve tüm eski + yeni testlerin %100 yeşil geçiş raporu.
