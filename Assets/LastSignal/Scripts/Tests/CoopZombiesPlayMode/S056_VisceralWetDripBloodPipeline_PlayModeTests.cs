using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
#if LS_HAS_NGO
using Unity.Netcode;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S056_VisceralWetDripBloodPipeline_PlayModeTests
    {
        private const string WetDripShaderName = "LastSignal/VFX/Blood/WetDripDecal";
        private const string WallDripAtlasResourcesPath = "VFX/Blood/T_LS_BloodWallDrip_Atlas2x2";
        private const string WallDripAtlasAssetPath = "Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas2x2.png";
        private const string LowPolyBloodMaterialAssetPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat";
        private const string PcRendererAssetPath = "Assets/LastSignal/Settings/Rendering/PC_Renderer.asset";

        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoopGoreSettings.ResetForTests();
            DestroyAnyLazySingletons();
        }

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
            DestroyAnyLazySingletons();
        }

        [UnityTest]
        public IEnumerator FullBunkerRoom_ShotgunKillAndArterialSpurt_PaintsWallDripBasePuddleAndDries()
        {
            CreateEnclosedBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool(LightingQualityPreset.High);
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopVfxPoolManager vfx = CreateVfxPoolManager();
            yield return null;

            // Verify open directions outside the room yield zero mid-air decals.
            int skyScheduled = decalPool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 3.0f, -15f),
                new Vector3(0f, 12.0f, -15f),
                rayCount: 3,
                severity01: 0.70f,
                seed: 101u);
            int openWallSlot = decalPool.ProjectWallExitSplatter(
                new Vector3(0f, 2.0f, -15f),
                Vector3.back,
                sizeScale: 1.0f,
                requireSolidSurface: true);

            Assert.That(skyScheduled, Is.EqualTo(0), "Open sky ballistic spray must schedule 0 impacts.");
            Assert.That(openWallSlot, Is.EqualTo(-1), "Solid surface enforcement must reject open air wall decals.");
            Assert.That(decalPool.TotalActiveDecals, Is.EqualTo(0));

            // Fire lethal shotgun impact + arterial fountain aimed toward the north concrete wall (+Z).
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.KillOrDismember,
                HitZoneKind.Head,
                new Vector3(0f, 1.25f, 0.50f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 25,
                OverclockTier.Tier0);

            int fountainHandle = sprayPool.AcquireArterialFountain(
                null,
                new Vector3(0f, 1.20f, 0.50f),
                Vector3.forward);
            Assert.That(fountainHandle, Is.GreaterThanOrEqualTo(0));

            const float dt = 1f / 60f;
            for (int f = 0; f < 210; f++) // 3.5 seconds
            {
                sprayPool.StepPool(dt);
                vfx.StepSimulation(dt);
                decalPool.StepPools(dt);
            }

            Assert.That(decalPool.TotalBallisticImpactsLanded, Is.GreaterThanOrEqualTo(2));
            Assert.That(decalPool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(decalPool.TotalWallBasePuddlesSpawned, Is.GreaterThanOrEqualTo(1));

            int matureSlot = -1;
            float maxDripProgress = 0f;
            for (int s = 0; s < CoopExpandingBloodDecalPool.WallDripDecalPoolCapacity; s++)
            {
                DecalProjector proj = decalPool.GetWallDripProjector(s);
                if (proj == null || !proj.gameObject.activeSelf)
                    continue;

                Assert.That(Vector3.Dot(proj.transform.up, Vector3.up), Is.GreaterThan(0.99f),
                    $"Wall drip slot {s} must align vertically with gravity.");

                float progress = decalPool.GetWallDripProgress(s);
                if (progress > maxDripProgress)
                {
                    maxDripProgress = progress;
                    matureSlot = s;
                }
            }

            Assert.That(matureSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(maxDripProgress, Is.GreaterThanOrEqualTo(0.90f),
                $"Expected completed gravity drip >= 0.90 after 3.5s, got {maxDripProgress:F3}.");

            // Step an additional 18 seconds -> verify real-time coagulation drying advances past wet hold.
            for (int f = 0; f < 1080; f++)
            {
                sprayPool.StepPool(dt);
                vfx.StepSimulation(dt);
                decalPool.StepPools(dt);
            }

            float maxDryProgress = 0f;
            for (int s = 0; s < CoopExpandingBloodDecalPool.WallDripDecalPoolCapacity; s++)
            {
                float dry = decalPool.GetSlotDryProgress(s, isWallDrip: true);
                if (dry > maxDryProgress)
                    maxDryProgress = dry;
            }

            Assert.That(decalPool.GetSlotDryProgress(matureSlot, isWallDrip: true), Is.GreaterThan(0.20f),
                $"Mature wall drip slot {matureSlot} should coagulate visibly after 21.5s.");
            Assert.That(maxDryProgress, Is.GreaterThan(0.20f));
        }

        [UnityTest]
        public IEnumerator FortyWoundedAndCrawlerZombies_PlusFourPlayerFire_EnforcesCapAndZeroGc()
        {
            CreateEnclosedBunkerCorner(floorScale: 60f, wallWidth: 30f, northWallZ: 2.2f, westWallX: -8.0f);
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool(LightingQualityPreset.High);
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopVfxPoolManager vfx = CreateVfxPoolManager();

            const int zombieCount = 40;
            var emitters = new CoopZombieBleedTrailEmitter[zombieCount];
            var positions = new Vector3[zombieCount];
            var healthRatios = new float[zombieCount];
            var isCrawlers = new bool[zombieCount];

            for (int i = 0; i < zombieCount; i++)
            {
                positions[i] = new Vector3((i % 10) * 1.4f - 6.0f, 0f, -6.0f + (i / 10) * 1.6f);
                emitters[i] = CreateBleedEmitter(positions[i]);
                if (i < 20)
                {
                    healthRatios[i] = 0.45f; // wounded jogging
                    isCrawlers[i] = false;
                }
                else if (i < 30)
                {
                    healthRatios[i] = 0.15f; // critical stagger
                    isCrawlers[i] = false;
                }
                else
                {
                    healthRatios[i] = 0.30f; // leg-severed crawler
                    isCrawlers[i] = true;
                }
            }
            yield return null;

            const float dt = 1f / 60f;
            var playerTargets = new[]
            {
                new Vector3(-3.0f, 1.30f, 0.8f),
                new Vector3(-1.0f, 1.45f, 0.8f),
                new Vector3(1.0f, 1.25f, 0.8f),
                new Vector3(3.0f, 1.40f, 0.8f)
            };

            // Warm up 15 frames so every pool, trail emitter, particle burst & pending impact queue is hot.
            sprayPool.AcquireArterialFountain(null, new Vector3(0f, 1.25f, 0.9f), Vector3.forward);
            for (int w = 0; w < 15; w++)
            {
                for (int i = 0; i < zombieCount; i++)
                {
                    positions[i].x += 0.08f;
                    if (positions[i].x > 7.0f)
                        positions[i].x = -6.0f;
                    emitters[i].StepTrail(positions[i], dt, healthRatios[i], isDead: false, isCrawlers[i], isCrawlers[i] ? (byte)0x04 : (byte)0);
                }

                for (int p = 0; p < 4; p++)
                {
                    vfx.OnWeaponHitConfirmed(
                        p == 0 ? HitFeedbackTier.KillOrDismember : HitFeedbackTier.CriticalHead,
                        HitZoneKind.Head,
                        playerTargets[p],
                        Vector3.back,
                        isEnvironment: false,
                        spDelta: 15,
                        OverclockTier.Tier0);
                }

                sprayPool.StepPool(dt);
                vfx.StepSimulation(dt);
                decalPool.StepPools(dt);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                for (int i = 0; i < zombieCount; i++)
                {
                    positions[i].x += 0.05f;
                    if (positions[i].x > 7.0f)
                    {
                        positions[i].x = -6.0f;
                        emitters[i].ResetTrail(positions[i]);
                    }
                    emitters[i].StepTrail(positions[i], dt, healthRatios[i], isDead: false, isCrawlers[i], isCrawlers[i] ? (byte)0x04 : (byte)0);
                }

                if ((f & 1) == 0)
                {
                    int p = (f >> 1) & 3;
                    vfx.OnWeaponHitConfirmed(
                        HitFeedbackTier.CriticalHead,
                        HitZoneKind.Head,
                        playerTargets[p],
                        Vector3.back,
                        isEnvironment: false,
                        spDelta: 15,
                        OverclockTier.Tier0);
                }

                if (f % 20 == 0)
                    sprayPool.AcquireArterialFountain(null, playerTargets[f % 4], Vector3.forward);

                sprayPool.StepPool(dt);
                vfx.StepSimulation(dt);
                decalPool.StepPools(dt);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                $"40 wounded/crawler zombies + 4-player combat fire must allocate 0 B/frame GC (allocated {afterBytes - beforeBytes} bytes).");
            Assert.That(decalPool.TotalActiveDecals, Is.LessThanOrEqualTo(120));
            Assert.That(decalPool.ActiveBleedTrailCount, Is.GreaterThan(0));
            Assert.That(decalPool.ActiveWallDripCount, Is.GreaterThan(0));
            Assert.That(decalPool.ActiveDripDecalCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator ZeroNetworkBandwidthContract_BloodPoolContainsZeroNetworkBehaviours()
        {
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool(LightingQualityPreset.High);
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopGoreVfxPool gorePool = CreateGoreVfxPool();
            CoopZombieBleedTrailEmitter bleedEmitter = CreateBleedEmitter(Vector3.zero);
            yield return null;

            GameObject[] clientOnlyRoots =
            {
                decalPool.gameObject,
                sprayPool.gameObject,
                gorePool.gameObject,
                bleedEmitter.gameObject
            };

            for (int r = 0; r < clientOnlyRoots.Length; r++)
            {
                GameObject root = clientOnlyRoots[r];
#if LS_HAS_NGO
                Assert.That(root.GetComponentsInChildren<NetworkObject>(true).Length, Is.EqualTo(0),
                    $"'{root.name}' hierarchy must contain 0 NetworkObject components.");
                Assert.That(root.GetComponentsInChildren<NetworkBehaviour>(true).Length, Is.EqualTo(0),
                    $"'{root.name}' hierarchy must contain 0 NetworkBehaviour components.");
#endif
                MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    if (behaviours[b] == null)
                        continue;

                    string typeName = behaviours[b].GetType().FullName ?? string.Empty;
                    Assert.That(typeName.Contains("NetworkBehaviour"), Is.False,
                        $"Unexpected NetworkBehaviour component '{typeName}' under '{root.name}'.");
                    Assert.That(typeName.Contains("NetworkObject"), Is.False,
                        $"Unexpected NetworkObject component '{typeName}' under '{root.name}'.");
                }
            }
        }

        [UnityTest]
        public IEnumerator QualityTierMatrixAndReducedGore_TransitionsCleanlyWithoutLeaks()
        {
            LogAssert.NoUnexpectedReceived();

            CreateEnclosedBunkerCorner();
            CoopExpandingBloodDecalPool pool = CreateDecalPool(LightingQualityPreset.High);
            yield return null;

            // Saturate on High across all 4 sub-pools + pending ballistic queue.
            for (int i = 0; i < 24; i++)
                pool.SpawnExpandingFloorPool(new Vector3((i % 6) * 0.6f - 1.5f, 0f, (i / 6) * 0.6f - 1.5f));
            for (int i = 0; i < 24; i++)
                pool.SpawnAnimatedWallDrip(new Vector3((i % 12) * 0.35f - 1.8f, 1.25f, 1.98f), Vector3.back);
            for (int i = 0; i < 36; i++)
                pool.SpawnBleedTrailMark(new Vector3((i % 9) * 0.4f - 1.6f, 0f, (i / 9) * 0.4f - 0.5f), Vector3.forward, isCrawlerDrag: (i & 1) == 0, severity01: 0.85f);
            pool.SpawnGroundBloodSplatterCluster(Vector3.zero, Vector3.forward, 12);
            pool.SpawnGroundBloodSplatterCluster(Vector3.right * 1.5f, Vector3.forward, 12);
            pool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.2f, 0.5f), Vector3.forward * 8.0f, rayCount: 4, severity01: 0.9f, seed: 77u);

            Assert.That(pool.TotalActiveDecals, Is.LessThanOrEqualTo(120));
            Assert.That(pool.ActiveWallDripCount, Is.GreaterThan(0));
            Assert.That(pool.ActiveBleedTrailCount, Is.GreaterThan(0));

            // High -> Medium (<= 60)
            pool.ApplyQualityPreset(LightingQualityPreset.Medium);
            Assert.That(pool.TotalActiveDecals, Is.LessThanOrEqualTo(60));
            Assert.That(pool.ActiveDecalCount, Is.LessThanOrEqualTo(16));
            Assert.That(pool.ActiveDripDecalCount, Is.LessThanOrEqualTo(20));
            Assert.That(pool.ActiveWallDripCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.ActiveBleedTrailCount, Is.LessThanOrEqualTo(12));

            // Medium -> Low (<= 24, 0 wall drips, 0 bleed trails)
            pool.ApplyQualityPreset(LightingQualityPreset.Low);
            Assert.That(pool.TotalActiveDecals, Is.LessThanOrEqualTo(24));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.ActiveDripDecalCount, Is.LessThanOrEqualTo(12));

            // ReducedGore ON -> 0 active across ALL 4 sub-pools + 0 pending impacts
            CoopGoreSettings.SetReducedGore(true);
            Assert.That(pool.TotalActiveDecals, Is.EqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));
            Assert.That(pool.ActivePendingImpactCount, Is.EqualTo(0));

            // ReducedGore OFF + High -> emits cleanly again
            CoopGoreSettings.SetReducedGore(false);
            pool.ApplyQualityPreset(LightingQualityPreset.High);
            Assert.That(pool.SpawnExpandingFloorPool(Vector3.zero), Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.25f, 1.98f), Vector3.back), Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.SpawnBleedTrailMark(Vector3.zero, Vector3.forward, isCrawlerDrag: true, severity01: 0.9f), Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActiveBleedTrailCount, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator ShaderAtlasAndRendererIntegrity_DBufferActiveAndZeroShaderErrors()
        {
            yield return null;

            Shader wetDripShader = Shader.Find(WetDripShaderName);
            Assert.That(wetDripShader, Is.Not.Null, $"Shader '{WetDripShaderName}' not found.");
            Assert.That(wetDripShader.isSupported, Is.True, $"Shader '{WetDripShaderName}' is not supported.");

            Texture2D wallAtlas = Resources.Load<Texture2D>(WallDripAtlasResourcesPath);
            Assert.That(wallAtlas, Is.Not.Null, $"Resources atlas '{WallDripAtlasResourcesPath}' failed to load.");
            Assert.That(wallAtlas.width, Is.EqualTo(512));
            Assert.That(wallAtlas.height, Is.EqualTo(512));

#if UNITY_EDITOR
            Assert.That(ShaderUtil.ShaderHasError(wetDripShader), Is.False,
                $"Shader '{WetDripShaderName}' reported shader compilation errors.");

            var importer = AssetImporter.GetAtPath(WallDripAtlasAssetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null, $"Missing TextureImporter at '{WallDripAtlasAssetPath}'.");
            Assert.That(importer.sRGBTexture, Is.False,
                "Wall-drip atlas must remain linear (sRGBTexture == false).");

            Material lpBloodMat = AssetDatabase.LoadAssetAtPath<Material>(LowPolyBloodMaterialAssetPath);
            Assert.That(lpBloodMat, Is.Not.Null, $"Missing material at '{LowPolyBloodMaterialAssetPath}'.");
            Assert.That(lpBloodMat.GetFloat("_Smoothness"), Is.GreaterThanOrEqualTo(0.80f),
                "LP_BloodDecal_Splatter must preserve wet glossiness >= 0.80.");

            UnityEngine.Object[] rendererAssets = AssetDatabase.LoadAllAssetsAtPath(PcRendererAssetPath);
            Assert.That(rendererAssets, Is.Not.Null.And.Length.GreaterThan(0),
                $"Failed to load PC_Renderer assets at '{PcRendererAssetPath}'.");

            DecalRendererFeature decalFeature = null;
            for (int i = 0; i < rendererAssets.Length; i++)
            {
                if (rendererAssets[i] is DecalRendererFeature feature)
                {
                    decalFeature = feature;
                    break;
                }
            }

            Assert.That(decalFeature, Is.Not.Null, "PC_Renderer.asset must contain a DecalRendererFeature.");

            using var so = new SerializedObject(decalFeature);
            SerializedProperty activeProp = so.FindProperty("m_Active");
            SerializedProperty settingsProp = so.FindProperty("m_Settings");
            SerializedProperty techniqueProp = settingsProp?.FindPropertyRelative("technique");
            SerializedProperty dBufferProp = settingsProp?.FindPropertyRelative("dBufferSettings");
            SerializedProperty surfaceDataProp = dBufferProp?.FindPropertyRelative("surfaceData");

            Assert.That(activeProp, Is.Not.Null);
            Assert.That(activeProp.boolValue, Is.True, "DecalRendererFeature must be active.");
            Assert.That(techniqueProp, Is.Not.Null);
            Assert.That(techniqueProp.intValue, Is.EqualTo(2),
                "PC_Renderer.asset DecalRendererFeature m_Settings.technique must match 2.");
            Assert.That(surfaceDataProp, Is.Not.Null);
            Assert.That(surfaceDataProp.intValue, Is.EqualTo(1),
                "PC_Renderer.asset DecalRendererFeature dBufferSettings.surfaceData must match 1.");

            string shaderSource = File.ReadAllText(Path.GetFullPath("Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader"));
            Assert.That(shaderSource.Contains("UniversalFragmentPBR"), Is.False,
                "WetDripDecal ScreenSpace pass must not call UniversalFragmentPBR (skybox GlossyEnvironmentReflection tints dark indoor blood blue).");
            Assert.That(shaderSource.Contains("EvaluateWetBloodLight"), Is.True);
            Assert.That(shaderSource.Contains("#pragma editor_sync_compilation"), Is.True,
                "WetDripDecal shader must enforce #pragma editor_sync_compilation so blood decals never render cyan placeholders.");

            ShaderVariantCollection bloodSvc = Resources.Load<ShaderVariantCollection>("VFX/Blood/SVC_LS_BloodPipeline");
            Assert.That(bloodSvc, Is.Not.Null, "Prewarmed blood ShaderVariantCollection missing from Resources/VFX/Blood/.");
            Assert.That(bloodSvc.variantCount, Is.GreaterThan(0));
#endif
        }

        [UnityTest]
        public IEnumerator RealPhysicsBloodParticles_CollideAndPaintSurfaces_WithZeroSkyboxBlueLeak()
        {
            CreateEnclosedBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool(LightingQualityPreset.High);
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopVfxPoolManager vfx = CreateVfxPoolManager();
            CoopGoreVfxPool gorePool = CreateGoreVfxPool();
            yield return null;

            // Every blood ParticleSystem across all three VFX pools must send real physics collision events via CoopPhysicsBloodCollisionRelay.
            ParticleSystem[] spraySystems = sprayPool.GetComponentsInChildren<ParticleSystem>(true);
            int checkedFountains = 0;
            for (int i = 0; i < spraySystems.Length; i++)
            {
                if (!spraySystems[i].name.StartsWith("ArterialFountain_", StringComparison.Ordinal))
                    continue;
                checkedFountains++;
                Assert.That(spraySystems[i].collision.enabled, Is.True);
                Assert.That(spraySystems[i].collision.sendCollisionMessages, Is.True);
                Assert.That(spraySystems[i].GetComponent<CoopPhysicsBloodCollisionRelay>(), Is.Not.Null);
            }
            Assert.That(checkedFountains, Is.EqualTo(CoopArterialSprayPool.PoolCapacity));

            ParticleSystem[] vfxSystems = vfx.GetComponentsInChildren<ParticleSystem>(true);
            int checkedVfxBlood = 0;
            for (int i = 0; i < vfxSystems.Length; i++)
            {
                string n = vfxSystems[i].name;
                if (n != "BloodParticles" && n != "BloodStreamDroplets")
                    continue;
                checkedVfxBlood++;
                Assert.That(vfxSystems[i].collision.enabled, Is.True);
                Assert.That(vfxSystems[i].collision.sendCollisionMessages, Is.True);
                Assert.That(vfxSystems[i].GetComponent<CoopPhysicsBloodCollisionRelay>(), Is.Not.Null);
            }
            Assert.That(checkedVfxBlood, Is.EqualTo(CoopVfxPoolManager.MaxBloodImpacts * 2));

            ParticleSystem[] goreSystems = gorePool.GetComponentsInChildren<ParticleSystem>(true);
            int checkedGoreBlood = 0;
            for (int i = 0; i < goreSystems.Length; i++)
            {
                string n = goreSystems[i].name;
                if (n != "ArterialSpurt" && n != "ArterialSpray")
                    continue;
                checkedGoreBlood++;
                Assert.That(goreSystems[i].collision.enabled, Is.True);
                Assert.That(goreSystems[i].collision.sendCollisionMessages, Is.True);
                Assert.That(goreSystems[i].GetComponent<CoopPhysicsBloodCollisionRelay>(), Is.Not.Null);
            }
            Assert.That(checkedGoreBlood, Is.EqualTo(CoopGoreVfxPool.StumpPoolCapacity + CoopGoreVfxPool.BloodBurstPoolCapacity));

            // Verify zero un-warmed ThirdParty Vefects ShaderGraph renderers are enabled inside BloodBurstsPool.
            Renderer[] burstRenderers = vfx.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < burstRenderers.Length; i++)
            {
                Renderer rend = burstRenderers[i];
                if (rend == null || !rend.enabled)
                    continue;
                string shName = rend.sharedMaterial != null && rend.sharedMaterial.shader != null
                    ? rend.sharedMaterial.shader.name
                    : string.Empty;
                Assert.That(shName.StartsWith("Vefects/", StringComparison.OrdinalIgnoreCase), Is.False,
                    $"Un-warmed external shader '{shName}' must remain disabled to prevent cyan async shader boxes.");
            }

            // Fire both an arterial fountain toward floor/wall and a lethal hit, then let real Unity physics step so OnParticleCollision fires.
            sprayPool.AcquireArterialFountain(null, new Vector3(0f, 1.15f, 0.70f), (Vector3.forward * 0.75f + Vector3.down * 0.65f).normalized);
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.KillOrDismember,
                HitZoneKind.Head,
                new Vector3(0f, 1.15f, 0.50f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 25,
                OverclockTier.Tier0);

            for (int i = 0; i < 36; i++)
                yield return new WaitForFixedUpdate();

            Assert.That(decalPool.TotalPhysicalParticleImpacts, Is.GreaterThan(0),
                "Colliding physical blood particles must trigger OnParticleCollision and paint surfaces instead of vanishing.");
            Assert.That(decalPool.TotalActiveDecals, Is.GreaterThan(0));

#if UNITY_EDITOR
            Material floorDecalMat = Resources.Load<Material>("VFX/Blood/M_LS_WetBloodDecal_Floor");
            Material wallDecalMat = Resources.Load<Material>("VFX/Blood/M_LS_WetBloodDecal_WallDrip");
            Assert.That(floorDecalMat, Is.Not.Null);
            Assert.That(wallDecalMat, Is.Not.Null);
            Color freshFloor = floorDecalMat.GetColor("_FreshCoreColor");
            Color freshWall = wallDecalMat.GetColor("_FreshCoreColor");
            Assert.That(freshFloor.r, Is.GreaterThan(freshFloor.g * 10f));
            Assert.That(freshFloor.r, Is.GreaterThan(freshFloor.b * 10f));
            Assert.That(freshWall.r, Is.GreaterThan(freshWall.g * 10f));
            Assert.That(freshWall.r, Is.GreaterThan(freshWall.b * 10f));
#endif
        }

        private void CreateEnclosedBunkerCorner(
            float floorScale = 16f,
            float wallWidth = 16f,
            float northWallZ = 2.0f,
            float westWallX = -2.0f)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "S056_BunkerFloor";
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(floorScale, 1f, floorScale);
            _spawned.Add(floor);

            var northWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            northWall.name = "S056_NorthConcreteWall";
            northWall.layer = 0;
            northWall.transform.position = new Vector3(0f, 2.0f, northWallZ + 0.2f);
            northWall.transform.localScale = new Vector3(wallWidth, 4f, 0.4f);
            _spawned.Add(northWall);

            var westWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            westWall.name = "S056_WestConcreteWall";
            westWall.layer = 0;
            westWall.transform.position = new Vector3(westWallX - 0.2f, 2.0f, 0f);
            westWall.transform.localScale = new Vector3(0.4f, 4f, wallWidth);
            _spawned.Add(westWall);

            Physics.SyncTransforms();
        }

        private CoopExpandingBloodDecalPool CreateDecalPool(LightingQualityPreset preset)
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("S056_ExpandingBloodDecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            pool.ApplyQualityPreset(preset);
            return pool;
        }

        private CoopArterialSprayPool CreateSprayPool()
        {
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);

            var go = new GameObject("S056_ArterialSprayPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopArterialSprayPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopGoreVfxPool CreateGoreVfxPool()
        {
            if (CoopGoreVfxPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);

            var go = new GameObject("S056_GoreVfxPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopGoreVfxPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopVfxPoolManager CreateVfxPoolManager()
        {
            if (CoopVfxPoolManager.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopVfxPoolManager.Instance.gameObject);

            var go = new GameObject("S056_VfxPoolManager");
            _spawned.Add(go);
            var vfx = go.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(null);
            return vfx;
        }

        private CoopZombieBleedTrailEmitter CreateBleedEmitter(Vector3 startPos)
        {
            var go = new GameObject("S056_ZombieBleedEmitter");
            go.transform.position = startPos;
            _spawned.Add(go);
            var emitter = go.AddComponent<CoopZombieBleedTrailEmitter>();
            emitter.ResetTrail(startPos);
            return emitter;
        }

        private static void DestroyAnyLazySingletons()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);
            if (CoopGoreVfxPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);
            if (CoopVfxPoolManager.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopVfxPoolManager.Instance.gameObject);
            if (CoopExplosiveGoreOrchestrator.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExplosiveGoreOrchestrator.Instance.gameObject);
            if (CoopBo6KillAudioController.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBo6KillAudioController.Instance.gameObject);
            if (CoopGoreCrunchAudioController.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreCrunchAudioController.Instance.gameObject);
            if (CoopBallisticGibPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBallisticGibPool.Instance.gameObject);
        }
    }
}
