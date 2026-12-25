# Combat impact audio provenance

The `impact*.ogg` files in this directory are copies of the supplied Kenney Impact Sounds assets under `Assets/ThirdParty/Audio/kenney_impact-sounds/Audio/`. Kenney Impact Sounds is CC0. These project-owned copies retain the audio content and set `forceToMono: 1` in their Unity import metadata so world-space impact cues use mono source audio. The vendor package and its metadata remain unchanged.

The `FleshImpact_*.wav` files are project-owned derivatives of the supplied CC0 visceral bullet impact recording, as documented in the combat feedback implementation report.

## S032A Sonniss GDC 2026 Combat Feedback Transients

The `S032A_*.wav` mono PCM transients (`44.1 kHz`, `Decompress On Load`, `Force To Mono = ON`, peak normalized to `-1.0 dB`) are non-destructive trimmed/layered derivatives of the imported royalty-free Sonniss GDC 2026 Game Audio Bundle clips under `Assets/LastSignal/Audio/Sonniss Audio/`:

- `S032A_BodyTick_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Board Game - Sound Set Kit for Tabletop and Digital Games/UIClick_UI Button Analog Vintage Double Click Neutral Dry Press 11_ESM_BG.wav`
- `S032A_BodyTick_02.wav`: `Sonniss.com-GDC2026-GameAudioBundle3of5/InMotionAudio - USA Hotel/MECHClik_USALightSwitch_On05_InMotionAudio_USAHotel.wav`
- `S032A_BodyTick_03.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Cinematic Sound Design - Interface & Infographics/Interface Percussion Snap.wav`
- `S032A_ArmorClank_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - HD Game Materials/METLImpt_Metal Old File Impact Tap Against Tire Iron Metallic Hit 01_ESM_HDGM.wav`
- `S032A_ArmorClank_02.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Cinematic Sound Design - Hybrid Game & UI Elements/Foley Coin Flip Single Fast.wav`
- `S032A_ArmorClank_03.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - HD Lock And Mechanism Sound Design Kit/METLTonl_Item Spring Wire Impact Flick Top Clatter Light Tap Roll Handling Short 01_ESM_HDLM.wav`
- `S032A_HeadshotCrack_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Alexander Kopeikin - 100 kHz Designed Ice/ice, crack, ice block snapping-001.wav`
- `S032A_HeadshotCrack_02.wav`: `Sonniss.com-GDC2026-GameAudioBundle3of5/InMotionAudio - Christmas Cracker/OBJMisc_CrackerPull_WithBang_Effected_03_InMotionAudio_ChristmasCracker.wav`
- `S032A_HeadshotCrack_03.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Tower Defense Game/WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav`
- `S032A_KillChirp_Std_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Fantasy Game 2 - Sound Kit for Enchanted Realms/UIAlert_Collect Scifi Futuristic Electronic Bass Burst Sweep Heavy 04_ESM_FG2.wav`
- `S032A_KillChirp_Std_02.wav`: Layered `MECHLtch_Click Deep Mechanism Latch Button Nearfield Thunk 02_ESM_HDLM.wav` + `Interface Accept Glassy Snap.wav`
- `S032A_KillChirp_Std_03.wav`: Layered `FGHTImpt_Combat Punch Impact Light Hit Delay Crunchy Vintage Quick Smack 05_ESM_AG.wav` + `Interface Pop High Short.wav`
- `S032A_KillChirp_Head_01.wav`: Layered `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav` + `BEEPMed_Thermometer_Beep11_InMotionAudio_MedicalThermometer.wav`
- `S032A_KillChirp_Head_02.wav`: Layered `GOREMisc_Concrete_MetalPipe02_InMotionAudio_SinisterTextures5.wav` + `Interface Accept Glassy Snap.wav`
- `S032A_KillChirp_Head_03.wav`: Layered `WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav` + `Interface Sci-Fi Ping Down.wav`
- `S032A_MultiKillAccent_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle5of5/The Noisery - Moaning Metal/DSGNImpt_Metal Hit Thud Thump Low Ring Geofon 1_The Noisery_Moaning Metal.wav`
- `S032A_MultiKillAccent_02.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Elemental Mutation Whooshes and Impacts/ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav`

## S032C Spatial Flesh & Bone Impact Foley

The `Impacts/S032C_*.wav` mono 44.1 kHz 16-bit PCM clips (`Decompress On Load`, `Force To Mono = ON`, `3D = ON`, peak normalized to `-1.0 dB`) are trimmed non-destructive derivatives of Sonniss GDC 2026 Game Audio Bundle clips under `Assets/LastSignal/Audio/Sonniss Audio/`:

- `Impacts/S032C_FleshImpact_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle1of5/344 Audio - Cinematic Fight Vol. 1/FGHTImpt_4 x Punch, Body 02_344 Audio_Cinematic Fight Vol 1.wav`
- `Impacts/S032C_FleshImpact_02.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Anime Game/FGHTImpt_Combat Punch Impact Light Hit Delay Crunchy Vintage Quick Smack 05_ESM_AG.wav`
- `Impacts/S032C_FleshImpact_03.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Tower Defense Game/WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav`
- `Impacts/S032C_BoneCrack_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Alexander Kopeikin - 100 kHz Designed Ice/ice, surface cracking, fissure, fast, hard-003.wav`
- `Impacts/S032C_SkullPop_01.wav`: `Sonniss.com-GDC2026-GameAudioBundle2of5/Epic Stock Media - Halloween Game - Haunted House and Horror Audio Scare Kit/GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav`
