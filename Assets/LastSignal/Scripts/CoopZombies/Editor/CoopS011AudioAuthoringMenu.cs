using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S011 Editor Priority Audio authoring menu:
    /// Binds LastSignal.mixer bus groups, FreeWeaponSFX_v1.1 profiles for all 7 weapons,
    /// 4-tier CombatFeedback hitmarkers, ZombieHorrorPackageFree Tier 1 threats,
    /// zombie & station audio cues, NOX_SOUND surface footsteps, and Horror_Music_Pack loops into
    /// Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset.
    /// Assets/ThirdParty/ is treated strictly read-only.
    /// </summary>
    public static class CoopS011AudioAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/4. Build S011 Priority Audio Catalog";
        private const string CatalogAssetPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string MixerAssetPath = "Assets/LastSignal/Audio/Mixers/LastSignal.mixer";
        private const string WeaponSfxRoot = "Assets/ThirdParty/Audio/FreeWeaponSFX_v1.1/";
        private const string CombatFeedbackRoot = "Assets/LastSignal/Audio/CombatFeedback/";
        private const string ZombieSfxRoot = "Assets/ThirdParty/Audio/ZombieHorrorPackageFree/WAV/";
        private const string FootstepsRoot = "Assets/ThirdParty/Audio/Essentials_Series_NOX_SOUND/Footsteps_Essentials_NOX_SOUND/";
        private const string MusicRoot = "Assets/ThirdParty/Audio/Horror_Music_Pack_Starter_Kit/";

        [MenuItem(MenuPath)]
        public static void BuildPriorityAudioCatalog()
        {
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder("Assets/LastSignal/Audio/Config");

            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CoopAudioCatalogAsset>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }

            BindMixerAndGroups(catalog);
            BindWeaponProfiles(catalog);
            BindHitmarkerAndMeleeClips(catalog);
            BindThreatCriticalClips(catalog);
            BindZombieAndStationClips(catalog);
            BindFootstepClips(catalog);
            BindAmbienceAndMusicLoops(catalog);
            BindNoiseDecoyClips(catalog);
            CoopS017StationsAuthoringMenu.BindS017AudioClips(catalog);
            CoopS018SupplyBoxAndPowerUpsAuthoringMenu.BindS018AudioClips(catalog);

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
            Debug.Log($"[CoopZombies][S011] Built Priority Audio Catalog at {CatalogAssetPath} with {catalog.Weapons.Length} weapon profiles.");
        }

        private static void BindMixerAndGroups(CoopAudioCatalogAsset catalog)
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            catalog.MasterMixer = mixer;
            if (mixer == null)
                return;

            catalog.ThreatCriticalGroup = FindExactGroup(mixer, AudioBusPriorityConfig.BusThreatCritical);
            catalog.CombatFeedbackGroup = FindExactGroup(mixer, AudioBusPriorityConfig.BusCombatFeedback);
            catalog.WeaponsPlayerGroup = FindExactGroup(mixer, AudioBusPriorityConfig.BusWeaponsPlayer);
            catalog.StationsVoGroup = FindExactGroup(mixer, AudioBusPriorityConfig.BusStationsVo);
            catalog.AmbienceFoleyGroup = FindExactGroup(mixer, AudioBusPriorityConfig.BusAmbienceFoley);
        }

        private static AudioMixerGroup FindExactGroup(AudioMixer mixer, string exactName)
        {
            if (mixer == null || string.IsNullOrEmpty(exactName))
                return null;

            AudioMixerGroup[] matches = mixer.FindMatchingGroups(exactName);
            if (matches != null)
            {
                for (int i = 0; i < matches.Length; i++)
                {
                    if (matches[i] != null && string.Equals(matches[i].name, exactName, StringComparison.Ordinal))
                        return matches[i];
                }
            }

            Debug.LogWarning($"[CoopZombies][S011] Exact AudioMixerGroup '{exactName}' was not found in {MixerAssetPath}.");
            return null;
        }

        private static void BindWeaponProfiles(CoopAudioCatalogAsset catalog)
        {
            AudioClip[] hgnPunch = LoadClips(
                WeaponSfxRoot + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_01.wav",
                WeaponSfxRoot + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_02.wav",
                WeaponSfxRoot + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_03.wav");
            AudioClip[] hgnTail = LoadClips(
                WeaponSfxRoot + "Handgun/Gunshots/sfx_wpn_hgn_tail_01.wav",
                WeaponSfxRoot + "Handgun/Gunshots/sfx_wpn_hgn_tail_02.wav");
            AudioClip[] hgnStart = LoadClips(WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_01_slideLock.wav");
            AudioClip[] hgnMagOut = LoadClips(WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_02_magOut.wav");
            AudioClip[] hgnMagIn = LoadClips(
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_04_magIn.wav",
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_03_magDraw.wav");
            AudioClip[] hgnChamber = LoadClips(WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_05_charge.wav");
            AudioClip[] hgnEquip = LoadClips(
                WeaponSfxRoot + "Handgun/Foley/sfx_wpn_hgn_foley_equip_01.wav",
                WeaponSfxRoot + "Handgun/Foley/sfx_wpn_hgn_foley_equip_02.wav");
            AudioClip[] hgnDry = LoadClips(
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_01_slideLock.wav",
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_05_charge.wav");

            AudioClip[] arPunch = LoadClips(
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_01.wav",
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_02.wav",
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_03.wav");
            AudioClip[] arTail = LoadClips(
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_01.wav",
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_02.wav");
            AudioClip[] arStart = LoadClips(WeaponSfxRoot + "AssaultRifle/Reload/sfx_wpn_ar_reload_02_magDraw.wav");
            AudioClip[] arMagOut = LoadClips(WeaponSfxRoot + "AssaultRifle/Reload/sfx_wpn_ar_reload_01_magOut.wav");
            AudioClip[] arMagIn = LoadClips(WeaponSfxRoot + "AssaultRifle/Reload/sfx_wpn_ar_reload_03_magIn.wav");
            AudioClip[] arChamber = LoadClips(WeaponSfxRoot + "AssaultRifle/Reload/sfx_wpn_ar_reload_04_charge.wav");
            AudioClip[] arEquip = LoadClips(
                WeaponSfxRoot + "AssaultRifle/Foley/sfx_wpn_ar_foley_equip_01.wav",
                WeaponSfxRoot + "AssaultRifle/Foley/sfx_wpn_ar_foley_equip_02.wav");
            AudioClip[] arDry = LoadClips(
                WeaponSfxRoot + "AssaultRifle/Reload/sfx_wpn_ar_reload_04_charge.wav",
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_01_slideLock.wav");

            AudioClip[] sgnPunch = LoadClips(
                WeaponSfxRoot + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_01.wav",
                WeaponSfxRoot + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_02.wav",
                WeaponSfxRoot + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_03.wav");
            AudioClip[] sgnTail = LoadClips(
                WeaponSfxRoot + "Shotgun/Gunshots/sfx_wpn_sgn_tail_01.wav",
                WeaponSfxRoot + "Shotgun/Gunshots/sfx_wpn_sgn_tail_02.wav");
            AudioClip[] sgnStart = LoadClips(WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_02_pumpBack.wav");
            AudioClip[] sgnMagOut = LoadClips(WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav");
            AudioClip[] sgnMagIn = LoadClips(WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav");
            AudioClip[] sgnChamber = LoadClips(
                WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_05_pumpForward.wav",
                WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_01_charge.wav");
            AudioClip[] sgnEquip = LoadClips(
                WeaponSfxRoot + "Shotgun/Foley/sfx_wpn_sgn_foley_equip_01.wav",
                WeaponSfxRoot + "Shotgun/Foley/sfx_wpn_sgn_foley_equip_02.wav");
            AudioClip[] sgnDry = LoadClips(
                WeaponSfxRoot + "Shotgun/Reload/sfx_wpn_sgn_reload_01_charge.wav",
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_01_slideLock.wav");

            AudioClip[] glPunch = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_fire.wav");
            AudioClip[] arcTail = LoadClips(
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_01.wav",
                WeaponSfxRoot + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_02.wav");
            AudioClip[] glStart = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_01_breechOpen.wav");
            AudioClip[] glMagOut = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_02_casingExtract.wav");
            AudioClip[] glMagIn = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_03_projectileInsert.wav");
            AudioClip[] glChamber = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_04_breechClose.wav");
            AudioClip[] glDry = LoadClips(WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_01_breechOpen.wav");

            catalog.Weapons = new[]
            {
                MakeProfile("wpn_m9_9mm", 1.00f, hgnPunch, hgnTail, hgnStart, hgnMagOut, hgnMagIn, hgnChamber, hgnEquip, hgnDry),
                MakeProfile("wpn_357_revolver", 0.86f, hgnPunch, hgnTail, hgnStart, hgnMagOut, hgnMagIn, hgnChamber, hgnEquip, hgnDry),
                MakeProfile("wpn_compact_45", 1.15f, arPunch, arTail, arStart, arMagOut, arMagIn, arChamber, arEquip, arDry),
                MakeProfile("wpn_m870_pump", 1.00f, sgnPunch, sgnTail, sgnStart, sgnMagOut, sgnMagIn, sgnChamber, sgnEquip, sgnDry),
                MakeProfile("wpn_ar556_carbine", 1.00f, arPunch, arTail, arStart, arMagOut, arMagIn, arChamber, arEquip, arDry),
                MakeProfile("wpn_mk14_scout", 0.88f, arPunch, arTail, arStart, arMagOut, arMagIn, arChamber, arEquip, arDry),
                MakeProfile("wpn_arc_disruptor", 1.18f, glPunch, arcTail, glStart, glMagOut, glMagIn, glChamber, arEquip, glDry),
            };
        }

        private static void BindHitmarkerAndMeleeClips(CoopAudioCatalogAsset catalog)
        {
            catalog.HitBodyClips = LoadClips(
                CombatFeedbackRoot + "impactSoft_medium_000.ogg",
                CombatFeedbackRoot + "impactSoft_medium_001.ogg",
                CombatFeedbackRoot + "impactSoft_medium_002.ogg",
                CombatFeedbackRoot + "impactSoft_medium_003.ogg");

            catalog.HitArmorClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                CombatFeedbackRoot + "impactMetal_light_002.ogg",
                CombatFeedbackRoot + "impactMetal_light_003.ogg");

            catalog.HitCriticalClips = LoadClips(
                CombatFeedbackRoot + "impactMining_000.ogg",
                CombatFeedbackRoot + "impactMining_001.ogg",
                CombatFeedbackRoot + "impactMining_002.ogg",
                CombatFeedbackRoot + "impactMining_003.ogg");

            catalog.HitKillClips = LoadClips(
                CombatFeedbackRoot + "FleshImpact_01.wav",
                CombatFeedbackRoot + "FleshImpact_02.wav",
                CombatFeedbackRoot + "FleshImpact_03.wav",
                CombatFeedbackRoot + "FleshImpact_04.wav");

            catalog.MeleeSwingClips = LoadClips(
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_001.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_002.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_003.wav");

            catalog.MeleeImpactClips = LoadClips(
                ZombieSfxRoot + "Impact/Impact_Flesh_001.wav",
                ZombieSfxRoot + "Impact/Impact_Flesh_002.wav",
                ZombieSfxRoot + "Impact/Impact_Flesh_003.wav",
                CombatFeedbackRoot + "impactWood_light_000.ogg");

            catalog.MeleeKillClips = LoadClips(
                ZombieSfxRoot + "Impact/Impact_Flesh_Gory_Light_001.wav",
                ZombieSfxRoot + "Impact/Impact_Flesh_Gory_Light_002.wav",
                ZombieSfxRoot + "Blood/Blood_Splash_A_001.wav",
                ZombieSfxRoot + "Blood/Blood_Splash_A_002.wav");
        }

        private static void BindThreatCriticalClips(CoopAudioCatalogAsset catalog)
        {
            catalog.HowlerScreamClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Attack_A_001.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Attack_A_002.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Attack_A_003.wav");

            catalog.SignalHuskRoarClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Attack_A_001.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Attack_A_002.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Attack_A_003.wav");

            catalog.RunnerBreathClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_001.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_002.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_003.wav");

            catalog.TeammateDownedClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_001.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_002.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_003.wav");
        }

        private static void BindZombieAndStationClips(CoopAudioCatalogAsset catalog)
        {
            catalog.ZombieIdleClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_001.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_002.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Idle_A_003.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Idle_A_001.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Idle_A_002.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Idle_A_003.wav");

            catalog.ZombieAttackClips = LoadClips(
                ZombieSfxRoot + "Bite/Zombie_Attack_Bite_001.wav",
                ZombieSfxRoot + "Bite/Zombie_Attack_Bite_002.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Attack_A_001.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Attack_A_002.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Attack_A_001.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Attack_A_002.wav");

            catalog.ZombieHurtClips = LoadClips(
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Hurt_A_001.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Hurt_A_002.wav",
                ZombieSfxRoot + "VO/Zombie01/Zombie001_Hurt_A_003.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_001.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_002.wav",
                ZombieSfxRoot + "VO/Zombie03/Zombie003_Hurt_A_003.wav");

            catalog.ZombieDeathClips = LoadClips(
                ZombieSfxRoot + "BodyFall/Foley_BodyFall_001.wav",
                ZombieSfxRoot + "BodyFall/Foley_BodyFall_002.wav",
                ZombieSfxRoot + "BodyFall/Foley_BodyFall_003.wav");

            catalog.ZombieBarricadeTearClips = LoadClips(
                CombatFeedbackRoot + "impactWood_light_000.ogg",
                CombatFeedbackRoot + "impactWood_light_001.ogg",
                CombatFeedbackRoot + "impactWood_light_002.ogg",
                CombatFeedbackRoot + "impactWood_light_003.ogg",
                ZombieSfxRoot + "Eat/Zombie_Eat_001.wav",
                ZombieSfxRoot + "Eat/Zombie_Eat_002.wav",
                ZombieSfxRoot + "Eat/Zombie_Eat_003.wav");

            catalog.ZombieFootstepClips = LoadClips(
                ZombieSfxRoot + "Footsteps/Footsteps_Zombie_concret_001.wav",
                ZombieSfxRoot + "Footsteps/Footsteps_Zombie_concret_002.wav",
                ZombieSfxRoot + "Footsteps/Footsteps_Zombie_concret_003.wav",
                ZombieSfxRoot + "Footsteps/Footsteps_Zombie_concret_004.wav");

            catalog.ZombieCrawlClips = LoadClips(
                ZombieSfxRoot + "Foley/Foley_Crawling_A_001.wav",
                ZombieSfxRoot + "Foley/Foley_Crawling_A_002.wav",
                ZombieSfxRoot + "Foley/Foley_Crawling_A_003.wav");

            catalog.StationPurchaseClips = LoadClips(
                CombatFeedbackRoot + "impactMining_000.ogg",
                CombatFeedbackRoot + "impactMining_001.ogg",
                CombatFeedbackRoot + "impactMining_002.ogg",
                CombatFeedbackRoot + "impactMining_003.ogg");

            catalog.PowerGridOnlineClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                CombatFeedbackRoot + "impactMining_000.ogg",
                CombatFeedbackRoot + "impactMining_001.ogg");

            catalog.DoorUnlockClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                CombatFeedbackRoot + "impactMetal_light_002.ogg",
                CombatFeedbackRoot + "impactMetal_light_003.ogg");

            catalog.BarricadeRepairClips = LoadClips(
                CombatFeedbackRoot + "impactWood_light_000.ogg",
                CombatFeedbackRoot + "impactWood_light_001.ogg",
                CombatFeedbackRoot + "impactWood_light_002.ogg",
                CombatFeedbackRoot + "impactWood_light_003.ogg");

            catalog.BarricadeSlamClips = LoadClips(
                FootstepsRoot + "Footsteps_Wood/Footsteps_Wood_Run/Footsteps_Wood_Run_01.wav",
                FootstepsRoot + "Footsteps_Wood/Footsteps_Wood_Run/Footsteps_Wood_Run_02.wav",
                FootstepsRoot + "Footsteps_Wood/Footsteps_Wood_Run/Footsteps_Wood_Run_03.wav",
                FootstepsRoot + "Footsteps_Wood/Footsteps_Wood_Run/Footsteps_Wood_Run_04.wav",
                CombatFeedbackRoot + "impactWood_light_000.ogg",
                CombatFeedbackRoot + "impactWood_light_001.ogg",
                CombatFeedbackRoot + "impactWood_light_002.ogg",
                CombatFeedbackRoot + "impactWood_light_003.ogg");

            catalog.BarricadeSlideClips = LoadClips(
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_001.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_002.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_003.wav",
                CombatFeedbackRoot + "impactSoft_medium_000.ogg",
                CombatFeedbackRoot + "impactSoft_medium_001.ogg");

            catalog.BarricadeNailClackClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                CombatFeedbackRoot + "impactMetal_light_002.ogg",
                CombatFeedbackRoot + "impactMetal_light_003.ogg",
                CombatFeedbackRoot + "impactMining_000.ogg",
                CombatFeedbackRoot + "impactMining_001.ogg");
        }

        private static void BindFootstepClips(CoopAudioCatalogAsset catalog)
        {
            catalog.AsphaltFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Rock/Footsteps_Rock_Walk");
            catalog.ConcreteFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Tile/Footsteps_Tile_Walk");
            catalog.WoodFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Wood/Footsteps_Wood_Walk");
            catalog.MetalFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Metal/Footsteps_Metal_Walk");
            catalog.DirtFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_DirtyGround/Footsteps_DirtyGround_Walk");
            catalog.GrassFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Grass/Footsteps_Grass_Walk");
            catalog.GravelFootstepClips = LoadAllClipsInFolder(FootstepsRoot + "Footsteps_Gravel/Footsteps_Gravel_Walk");
            catalog.DefaultFootstepClips = catalog.ConcreteFootstepClips;
        }

        private static void BindAmbienceAndMusicLoops(CoopAudioCatalogAsset catalog)
        {
            catalog.NightAmbienceLoops = LoadClips(
                MusicRoot + "WAV_AMBIENCE_LOOP_Invoking_the_Man_Beast.wav",
                MusicRoot + "WAV_AMBIENCE_LOOP_Mirrored_Reflections.wav",
                MusicRoot + "WAV_AMBIENCE_LOOP_Tectonic_Shudders.wav");

            catalog.TensionMusicLoops = LoadClips(
                MusicRoot + "WAV_LIGHT_TENSION_LOOP_The_Urge_to_Kill.wav",
                MusicRoot + "WAV_TENSION_LOOP_The_Wood_Monster.wav");
        }

        public static void BindNoiseDecoyClips(CoopAudioCatalogAsset catalog)
        {
            if (catalog == null)
                return;

            CoopS016FairHordeAuthoringMenu.EnsureNoiseDecoyBeepWavImported();

            catalog.NoiseDecoyPinPullClips = LoadClips(
                WeaponSfxRoot + "Handgun/Reload/sfx_wpn_hgn_reload_01_slideLock.wav",
                WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_reload_02_casingExtract.wav");

            catalog.NoiseDecoyImpactClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                CombatFeedbackRoot + "impactMetal_light_002.ogg",
                CombatFeedbackRoot + "impactMetal_light_003.ogg");

            catalog.NoiseDecoyBeepClips = LoadClips(
                CoopS016FairHordeAuthoringMenu.NoiseDecoyBeepWavPath);

            catalog.NoiseDecoyDetonationClips = LoadClips(
                WeaponSfxRoot + "GrenadeLauncher/sfx_wpn_gl_explosion.wav");
        }

        private static CoopAudioCatalogAsset.WeaponAudioProfile MakeProfile(
            string weaponId,
            float basePitch,
            AudioClip[] punch,
            AudioClip[] tail,
            AudioClip[] start,
            AudioClip[] magOut,
            AudioClip[] magIn,
            AudioClip[] chamber,
            AudioClip[] equip,
            AudioClip[] dry)
        {
            return new CoopAudioCatalogAsset.WeaponAudioProfile
            {
                WeaponId = weaponId,
                BasePitch = basePitch,
                FirePunchClips = punch,
                FireTailClips = tail,
                ReloadStartClips = start,
                ReloadMagOutClips = magOut,
                ReloadMagInClips = magIn,
                ReloadChamberClips = chamber,
                EquipClips = equip,
                DryFireClips = dry
            };
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new List<AudioClip>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (clip != null)
                    list.Add(clip);
            }
            return list.ToArray();
        }

        private static AudioClip[] LoadAllClipsInFolder(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                return Array.Empty<AudioClip>();

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
            if (guids == null || guids.Length == 0)
                return Array.Empty<AudioClip>();

            var list = new List<AudioClip>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                    list.Add(clip);
            }
            return list.ToArray();
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
