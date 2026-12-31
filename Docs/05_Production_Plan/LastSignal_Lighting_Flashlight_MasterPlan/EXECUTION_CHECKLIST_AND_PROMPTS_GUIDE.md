# Last Signal — Antigravity Uygulama Kılavuzu & Sprint Kontrol Listesi

Bu arşiv, **SyntyPass almadan önce** *Last Signal* (`Unity 6000.5.0f1 / URP 17.5.0 Forward+`) projesinin el feneri, volümetrik huzme, kapalı bunker karanlığı, 1P ViewModel ışık dengesi ve URP post-processing/gölge hattını **production seviyesinde** tamamlamak için hazırlanmış **5 Faz / 10 Sprintlik** eksiksiz uygulama paketidir.

---

## 1. Antigravity'de Token Verimli Çalışma Kuralları

1. **Her Sprint = Yeni Temiz Sohbet (Fresh Chat):** Sprintler arasında sohbeti uzatma. Her sprinti yeni bir Antigravity konuşmasında başlat ve yalnızca o sprintin prompt dosyasını + `01_ANTIGRAVITY_CONTEXT_INDEX.md` tablosunda belirtilen **4–8 hedef dosyayı** context'e ekle.
2. **Unity Açık + MCP Bağlı + Auto Refresh Kapalı:**
   - Unity `6000.5.0f1` açık ve MCP bağlı olsun (ajan Editor authoring menülerini çalıştırıp EditMode/PlayMode testlerini doğrudan doğrulayabilsin).
   - Domain Reload takılmalarını önlemek için **Edit → Preferences → Asset Pipeline → Auto Refresh** ayarını sprint sırasında kapat, sprint sonunda aç.
   - Play Mode'da olmadığından emin ol.
3. **Git Checkpoint Disiplini:** Her faz bitiminde (veya her 2 sprintte bir) mutlaka temiz bir git commit al:
   - `git commit -m "chore(lighting): checkpoint before P1"`
   - `git commit -m "feat(lighting): complete Phase 1 tactical flashlight optics and lag"`
   - `git commit -m "feat(lighting): complete Phase 2 URP soft-depth volumetric beam and dust motes"`
   - `git commit -m "feat(lighting): complete Phase 3 AshCreek enclosed ceiling and dark ambient"`
   - `git commit -m "feat(lighting): complete Phase 4 URP volume hygiene, SSAO, dithering and shadows"`
   - `git commit -m "feat(lighting): complete Phase 5 lighting showcase corner and S055 regression gate"`
4. **Görsel Doğrulama (Her Faz Sonunda 30 Saniye):**
   - `CZ_Arena_AshCreek.unity` sahnesini aç → Play Mode'a gir → hem **1P** (normal) hem **3P** (`F5` veya `V`) hem de **Scene View** üzerinden el feneri konisini, duvar yakınındaki mesafe kırpmasını, karanlık köşe gölgelerini ve 1P kolların parlaklığını gözle kontrol et.

---

## 2. Sıralı Uygulama Kontrol Listesi

### Phase 1 — Dual-Layer Tactical Flashlight Optics & Dynamics
- [ ] **P1-S01 (`prompts/P1_S01_Tactical_Cookie_and_DualZone_Bounce_Light.md`)**: 512x512 çok halkalı taktiksel reflektör cookie + duvar yakını non-shadow `PointLight` bounce/spill dolgu ışığı (`ActiveSpotLightCount == 1` korunur).
- [ ] **P1-S02 (`prompts/P1_S02_Tactical_Angular_Lag_and_DualRig_Routing_Polish.md`)**: `CoopDualRigFlashlightRouter` aktifken devre dışı kalan açısal yay gecikmesini (`Quaternion.Slerp`) geri açma, yürüme/koşma mikro sallanması, ADS daralma ve 3P/Co-op pürüzsüzleştirme.

### Phase 2 — View-Aware URP Volumetric Beam Shader, Raycast Clamping & Dust Motes
- [ ] **P2-S03 (`prompts/P2_S03_URP_SoftDepth_ViewAware_Volumetric_Beam_Shader.md`)**: `LastSignal_FlashlightCone.shader` URP 17.5/Metal/D3D11 tam yeniden yazımı (`SampleSceneDepth` yumuşak kesişim, keskin Fresnel, **1P eksenel görüş solması** ile nişangâh önündeki sütlü sisin yok edilmesi, 3P sinematik huzme, prosedürel akan atmosfer gürültüsü).
- [ ] **P2-S04 (`prompts/P2_S04_Dynamic_SphereCast_Beam_Clamping_and_Dust_Motes.md`)**: `0 B/frame GC` `Physics.SphereCastNonAlloc` ile duvar önünde huzme uzunluğu kısaltma + yakın duvar bounce ışığı güçlendirme + fener içinde süzülen hafif toz zerreleri (`CoopFlashlightDustMotesPresenter`).

### Phase 3 — Enclosed Bunker Ceiling, Sky-Leak Seal & True Dark Ambient
- [ ] **P3-S05 (`prompts/P3_S05_AshCreek_Enclosed_Bunker_Ceiling_and_LightSeal.md`)**: `CZ_Arena_AshCreek.unity` test haritasının 3 bölgesinin tamamını (`Courtyard`, `NorthSignalYard`, `EastArmory`) kapatan, gölge atan, sökülebilir beton tavan, kirişler ve ışık sızdırmaz kenar çerçevesi (`Environment_BunkerCeiling_Temp`).
- [ ] **P3-S06 (`prompts/P3_S06_Dark_Ambient_Calibration_and_ViewModel_Fill_Balance.md`)**: `ArenaLightingDomain` mavi ortam ışığı sızıntısını temizleme (gerçek karanlık taban `#080B10`), acil çıkış/aplik/Stalker HDR kontrast dengesi ve parlak mavi 1P `ViewModelFillLight` (`0.42f`) yerine dinamik fener yansımasına bağlı loş 1P el dolgusu (`0.10–0.18f`).

### Phase 4 — URP 17.5 Post-Processing, SSAO, Dithering & Shadow Quality
- [ ] **P4-S07 (`prompts/P4_S07_URP_Volume_Profiles_Hygiene_ACES_Bloom_and_Dithering.md`)**: `DefaultVolumeProfile.asset` içindeki bozuk Unity test bileşenlerini temizleme, ACES Tonemapping + seçici HDR Bloom + SplitToning kalibrasyonu ve karanlıkta renk bantlanmasını (banding) yok eden `dithering = true` zorunluluğu.
- [ ] **P4-S08 (`prompts/P4_S08_SSAO_Shadow_Bias_and_ForwardPlus_Quality_Tiers.md`)**: `PC_Renderer.asset` SSAO contact-shadow ayarı, `PC_RPAsset.asset` & el feneri gölge bias/near-plane ince ayarı, Low/Medium/High kalite kademeleri ve `CoopVolumetricAtmosphereDirector` entegrasyon denetimi.

### Phase 5 — Pre-Synty Lighting Showcase Corner, Co-op Parity & Final Gate
- [ ] **P5-S09 (`prompts/P5_S09_PreSynty_Bunker_Lighting_Showcase_Corner.md`)**: `CZ_Arena_AshCreek` avlusunun bir köşesine (S039 NavMesh ve 4.5m koridor kurallarını bozmadan) kolonlar, çıtalı barikat/tel örgü gölge atıcılar, kasa yığınları, metal varil ve zombi silüeti içeren sökülebilir ışık test köşesi (`Environment_LightingShowcase_Temp`).
- [ ] **P5-S10 (`prompts/P5_S10_Full_Coop_Lighting_Regression_and_SyntyPass_Handoff_Gate.md`)**: Kapsamlı `S055` EditMode + PlayMode regresyon paketi, 4 oyunculu Co-op gölge/performans bütçesi doğrulaması, Metal & D3D11 shader derleme kontrolü, `0 B/frame GC` kapısı ve SyntyPass'e sıfır yeniden çalışma ile geçiş raporu.
