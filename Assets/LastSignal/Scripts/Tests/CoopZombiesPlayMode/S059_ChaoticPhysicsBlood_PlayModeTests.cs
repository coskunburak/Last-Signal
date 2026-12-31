using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S059_ChaoticPhysicsBlood_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoopGoreSettings.ResetForTests();
            DestroySingletons();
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
            DestroySingletons();
        }

        [UnityTest]
        public IEnumerator SurfaceTensionPhysics_SuppressesDripOnFineMist_AndEnablesStaggeredDripOnHeavySplash()
        {
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            // 1) Distant light pistol wall impact (> 2.8m) -> Row 0 FineMistRadial, DripMaxReach == 0f
            int lightSlot = pool.SpawnAnimatedWallDrip(
                new Vector3(-1.5f, 1.3f, 1.98f),
                Vector3.back,
                widthMeters: 0.65f,
                severity01: 0.32f,
                incomingVelocity: new Vector3(1.2f, 0.2f, 6.0f),
                distanceFromWoundM: 3.4f,
                isCastOffArc: false,
                isShotgunOrExplosive: false);

            Assert.That(lightSlot, Is.GreaterThanOrEqualTo(0));
            int lightTile = pool.GetWallDripTileIndex(lightSlot);
            Assert.That(lightTile, Is.InRange(0, 3), "Distant light hit must route to Row 0 FineMistRadial.");
            Assert.That(pool.GetWallDripMaxReach(lightSlot), Is.EqualTo(0f).Within(1e-5f));
            Material lightMat = pool.GetWallDripMaterial(lightSlot);
            Assert.That(lightMat, Is.Not.Null);
            Assert.That(lightMat.GetFloat("_DripMaxReach"), Is.EqualTo(0f).Within(1e-5f));

            // 2) Close oblique shotgun blast -> Row 2/3, DripMaxReach >= 0.50, non-zero VelocitySkew, composite satellite mist
            int beforeWallCount = pool.TotalWallDripsPlaced;
            int heavySlot = pool.SpawnAnimatedWallDrip(
                new Vector3(0.5f, 1.25f, 1.98f),
                Vector3.back,
                widthMeters: 0.95f,
                severity01: 0.92f,
                incomingVelocity: new Vector3(6.5f, 0.4f, 8.0f),
                distanceFromWoundM: 1.1f,
                isCastOffArc: false,
                isShotgunOrExplosive: true);

            Assert.That(heavySlot, Is.GreaterThanOrEqualTo(0));
            int heavyTile = pool.GetWallDripTileIndex(heavySlot);
            Assert.That(heavyTile, Is.InRange(8, 15), "Close heavy shotgun hit must route to Row 2 or Row 3.");
            Assert.That(pool.GetWallDripMaxReach(heavySlot), Is.GreaterThanOrEqualTo(0.50f));
            Assert.That(Mathf.Abs(pool.GetWallDripVelocitySkew(heavySlot)), Is.GreaterThan(0.15f));
            Assert.That(pool.TotalWallDripsPlaced - beforeWallCount, Is.GreaterThanOrEqualTo(2),
                "Heavy shotgun impact must also place composite non-dripping satellite mist decals.");
        }

        [UnityTest]
        public IEnumerator FloorCategories_RouteToCorrect4x4Rows_WithDirectionalAlignment()
        {
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            // 1) Corpse Pool -> Row 2 (Tiles 8..11)
            int corpseSlot = pool.SpawnExpandingFloorPool(new Vector3(-1f, 0f, -1f));
            Assert.That(corpseSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.GetDecalTileIndex(corpseSlot), Is.InRange(8, 11));
            Material corpseMat = pool.GetDecalMaterial(corpseSlot);
            Assert.That(corpseMat, Is.Not.Null);
            float seedCorpse = corpseMat.GetFloat("_OrganicSeedOffset");

            // 2) Scatter Cluster -> Row 1 (Tiles 4..7)
            int clusterPlaced = pool.SpawnGroundBloodSplatterCluster(new Vector3(1f, 0f, -1f), Vector3.forward, dropletCount: 3);
            Assert.That(clusterPlaced, Is.EqualTo(3));
            int scatterSlot = pool.LastDripDecalSlotIndex;
            Assert.That(pool.GetDripDecalTileIndex(scatterSlot), Is.InRange(4, 7));
            Material scatterMat = pool.GetDripDecalMaterial(scatterSlot);
            Assert.That(scatterMat, Is.Not.Null);
            float seedScatter = scatterMat.GetFloat("_OrganicSeedOffset");

            // 3) Crawler Drag -> Row 3 (Tiles 12..15), aligned along crawl direction
            int crawlSlot = pool.SpawnBleedTrailMark(new Vector3(0f, 0f, 0f), Vector3.right, isCrawlerDrag: true, severity01: 0.85f);
            Assert.That(crawlSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.GetBleedTrailTileIndex(crawlSlot), Is.InRange(12, 15));
            DecalProjector crawlProj = pool.GetBleedTrailProjector(crawlSlot);
            Assert.That(Vector3.Dot(crawlProj.transform.up, Vector3.right), Is.GreaterThan(0.95f));
            Material crawlMat = pool.GetBleedTrailMaterial(crawlSlot);
            Assert.That(crawlMat, Is.Not.Null);
            float seedCrawl = crawlMat.GetFloat("_OrganicSeedOffset");

            // 4) Ballistic Floor Spray -> Row 0 (Tiles 0..3), aligned along projected velocity
            int scheduled = pool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 1.15f, -2f),
                new Vector3(4.5f, 0.1f, 0f),
                rayCount: 1,
                severity01: 0.65f,
                seed: 777u);
            Assert.That(scheduled, Is.EqualTo(1));

            for (int i = 0; i < 15; i++)
                pool.StepPools(0.05f);

            int ballisticFloorSlot = pool.LastDripDecalSlotIndex;
            Assert.That(pool.GetDripDecalTileIndex(ballisticFloorSlot), Is.InRange(0, 3));
            DecalProjector ballisticProj = pool.GetDripDecalProjector(ballisticFloorSlot);
            Assert.That(Vector3.Dot(ballisticProj.transform.up, Vector3.right), Is.GreaterThan(0.95f));

            // Each slot must receive a distinct world-space chaos phase offset
            Assert.That(seedCorpse, Is.Not.EqualTo(seedScatter));
            Assert.That(seedScatter, Is.Not.EqualTo(seedCrawl));
        }

        [UnityTest]
        public IEnumerator FullChaoticBloodPipeline_60SteadyStateFrames_AllocatesZeroBytesPerFrame()
        {
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            yield return null;

            // Warmup all pools, shuffle-bags, satellite probes, and material writes
            for (int w = 0; w < 15; w++)
            {
                decalPool.SpawnAnimatedWallDrip(
                    new Vector3((w % 4) * 0.5f - 1.0f, 1.25f, 1.98f),
                    Vector3.back,
                    widthMeters: 0.85f,
                    severity01: 0.85f,
                    incomingVelocity: new Vector3(4.0f, 0.2f, 7.5f),
                    distanceFromWoundM: 1.2f,
                    isCastOffArc: (w & 1) == 0,
                    isShotgunOrExplosive: (w & 1) == 1);
                decalPool.SpawnExpandingFloorPool(new Vector3(0f, 0f, -1f));
                decalPool.SpawnGroundBloodSplatterCluster(new Vector3(1f, 0f, -1f), Vector3.forward, 3);
                decalPool.SpawnBleedTrailMark(new Vector3(-1f, 0f, -1f), Vector3.forward, isCrawlerDrag: true, severity01: 0.8f);
                decalPool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.3f, 0f), new Vector3(3.0f, 0.2f, 7.0f), 3, 0.8f, (uint)(w + 10));
                sprayPool.StepPool(0.05f);
                decalPool.StepPools(0.05f);
            }
            sprayPool.ReleaseAll();
            decalPool.ClearAll();

            // Prime steady-state frame cycle
            sprayPool.AcquireArterialFountain(null, new Vector3(0f, 1.25f, 0.2f), Vector3.forward);
            for (int w = 0; w < 5; w++)
            {
                sprayPool.StepPool(1f / 60f);
                decalPool.StepPools(1f / 60f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if ((f % 10) == 0)
                {
                    decalPool.SpawnAnimatedWallDrip(
                        new Vector3((f % 3) * 0.4f - 0.5f, 1.25f, 1.98f),
                        Vector3.back,
                        widthMeters: 0.85f,
                        severity01: 0.82f,
                        incomingVelocity: new Vector3(3.5f, 0.3f, 7.2f),
                        distanceFromWoundM: 1.3f,
                        isShotgunOrExplosive: true);
                    decalPool.SpawnBleedTrailMark(new Vector3(0f, 0f, 0f), Vector3.forward, isCrawlerDrag: (f & 1) == 0, severity01: 0.7f);
                    decalPool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.25f, 0f), new Vector3(-2.5f, 0.2f, 7.5f), 2, 0.75f, (uint)(f + 100));
                }

                sprayPool.StepPool(1f / 60f);
                decalPool.StepPools(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                $"S059 chaotic blood pipeline must allocate 0 B/frame steady-state GC (allocated {afterBytes - beforeBytes} bytes).");
        }

        [UnityTest]
        public IEnumerator ReducedGore_InstantlyWipesAllForensicDecalsAndSatellites()
        {
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            pool.SpawnAnimatedWallDrip(
                new Vector3(0f, 1.3f, 1.98f),
                Vector3.back,
                widthMeters: 0.95f,
                severity01: 0.90f,
                incomingVelocity: new Vector3(5.0f, 0.2f, 8.0f),
                distanceFromWoundM: 1.0f,
                isShotgunOrExplosive: true);
            pool.SpawnExpandingFloorPool(Vector3.zero);
            pool.SpawnBleedTrailMark(Vector3.zero, Vector3.forward, isCrawlerDrag: true, severity01: 0.9f);
            Assert.That(pool.TotalActiveDecals, Is.GreaterThanOrEqualTo(4));

            CoopGoreSettings.SetReducedGore(true, persist: false);
            Assert.That(pool.TotalActiveDecals, Is.EqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator ArterialFountainAndBloodBursts_NeverVanishMidAir_FallToFloorAndGrowPersistentFloorPools()
        {
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            yield return null;

            // 1) Verify shader depth fade & separate-axis air drag do not hide or stall falling blood droplets.
            Shader litParticleShader = Shader.Find(CoopBloodAssetLibrary.LitBloodParticleShaderName);
            Assert.That(litParticleShader, Is.Not.Null);
            var probeMat = new Material(litParticleShader);
            try
            {
                Assert.That(probeMat.GetFloat("_SoftParticlesFarFadeDistance"), Is.LessThanOrEqualTo(0.05f),
                    "Falling blood droplets must not fade invisible 25cm above the floor.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probeMat);
            }

            var probePsGo = new GameObject("ProbeAirDragPs");
            _spawned.Add(probePsGo);
            var probePs = probePsGo.AddComponent<ParticleSystem>();
            CoopBloodAssetLibrary.ApplyAirDrag(probePs, 2.4f, 0.16f);
            Assert.That(probePs.limitVelocityOverLifetime.separateAxes, Is.True);
            Assert.That(probePs.limitVelocityOverLifetime.limitY.constant, Is.GreaterThanOrEqualTo(15f));

            // 2) Launch a short 0.40s arterial fountain at zombie chest/neck height (1.45m) pointing slightly forward/up.
            var stumpGo = new GameObject("FlowingStump");
            stumpGo.transform.position = new Vector3(0f, 1.45f, -0.5f);
            stumpGo.transform.rotation = Quaternion.LookRotation((Vector3.forward * 0.7f + Vector3.up * 0.5f).normalized, Vector3.up);
            _spawned.Add(stumpGo);

            int handle = sprayPool.AcquireArterialFountain(
                stumpGo.transform,
                stumpGo.transform.position,
                Vector3.forward,
                durationOverrideSec: 0.40f);
            Assert.That(handle, Is.GreaterThanOrEqualTo(0));
            ParticleSystem fountainPs = sprayPool.GetFountainParticleSystem(handle);
            Assert.That(fountainPs, Is.Not.Null);

            // Step real physics ~0.46s (past the 0.40s emission duration) -> fountain enters Draining, airborne blood stays alive!
            for (int i = 0; i < 24; i++)
            {
                yield return new WaitForFixedUpdate();
                sprayPool.StepPool(Time.fixedDeltaTime);
                decalPool.StepPools(Time.fixedDeltaTime);
            }

            Assert.That(sprayPool.ActiveFountainCount, Is.EqualTo(0), "Active emission should finish after 0.40s.");
            Assert.That(sprayPool.DrainingFountainCount, Is.GreaterThanOrEqualTo(1),
                "Completed fountain must transition to Draining instead of deleting airborne blood mid-air.");
            Assert.That(fountainPs.particleCount, Is.GreaterThan(0),
                "Airborne blood particles must remain alive while falling toward the floor.");

            // 3) Continue stepping real physics so all airborne blood droplets collide with the floor and pool.
            for (int i = 0; i < 180 && (sprayPool.DrainingFountainCount > 0 || sprayPool.ActivePacketCount > 0); i++)
            {
                yield return new WaitForFixedUpdate();
                sprayPool.StepPool(Time.fixedDeltaTime);
                decalPool.StepPools(Time.fixedDeltaTime);
            }

            Assert.That(decalPool.TotalPhysicalParticleImpacts, Is.GreaterThan(0),
                "Falling arterial blood droplets must physically collide with the floor.");
            Assert.That(decalPool.TotalPhysicsFloorAccumulations, Is.GreaterThan(0),
                "Floor impacts must accumulate into persistent wet floor blood pools.");
            Assert.That(decalPool.ActiveDecalCount, Is.GreaterThan(0));
            Assert.That(sprayPool.DrainingFountainCount, Is.EqualTo(0),
                "Draining fountain must retire cleanly once all falling droplets have landed.");

            // 4) Verify HydrostaticMist on CoopExplosiveGoreOrchestrator uses full physics blood collision & long fall lifetime.
            var orchGo = new GameObject("S059_Orch");
            _spawned.Add(orchGo);
            var orch = orchGo.AddComponent<CoopExplosiveGoreOrchestrator>();
            orch.EnsureInitialized();
            ParticleSystem[] orchSystems = orch.GetComponentsInChildren<ParticleSystem>(true);
            int mistCount = 0;
            for (int i = 0; i < orchSystems.Length; i++)
            {
                if (!orchSystems[i].name.StartsWith("HydrostaticMist_", StringComparison.Ordinal))
                    continue;
                mistCount++;
                Assert.That(orchSystems[i].main.startLifetime.constantMin, Is.GreaterThanOrEqualTo(1.5f));
                Assert.That(orchSystems[i].collision.enabled, Is.True);
                Assert.That(orchSystems[i].collision.sendCollisionMessages, Is.True);
                Assert.That(orchSystems[i].GetComponent<CoopPhysicsBloodCollisionRelay>(), Is.Not.Null);
            }
            Assert.That(mistCount, Is.EqualTo(CoopExplosiveGoreOrchestrator.MistPoolCapacity));
        }

        [UnityTest]
        public IEnumerator PhysicalFloorImpacts_MergeSpatiallyWithoutFifoThrashing_PersistLongAndAllocateZeroGc()
        {
            LogAssert.NoUnexpectedReceived();
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            decalPool.ApplyQualityPreset(LightingQualityPreset.High);
            yield return null;

            int zoneASlot = -1;
            int zoneBSlot = -1;

            for (int i = 0; i < 40; i++)
            {
                float angle = i * 0.55f;
                float r = (i % 5) * 0.16f;
                Vector3 hitA = new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                Vector3 velA = new Vector3(Mathf.Cos(angle) * 4.5f, -4.0f, Mathf.Sin(angle) * 4.5f);
                float volA = (i & 1) == 0 ? 0.068f : 0.032f;
                int slotA = decalPool.HandlePhysicalBloodParticleImpact(hitA, Vector3.up, velA, volA, 0.92f);
                if (zoneASlot < 0 && volA >= 0.045f)
                    zoneASlot = slotA;
            }

            for (int i = 0; i < 40; i++)
            {
                float angle = i * 0.62f;
                float r = (i % 5) * 0.16f;
                Vector3 hitB = new Vector3(6.0f + Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                Vector3 velB = new Vector3(Mathf.Cos(angle) * 4.5f, -4.0f, Mathf.Sin(angle) * 4.5f);
                float volB = (i & 1) == 0 ? 0.068f : 0.032f;
                int slotB = decalPool.HandlePhysicalBloodParticleImpact(hitB, Vector3.up, velB, volB, 0.92f);
                if (zoneBSlot < 0 && volB >= 0.045f)
                    zoneBSlot = slotB;
            }

            Assert.That(zoneASlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(zoneBSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(zoneBSlot, Is.Not.EqualTo(zoneASlot));
            Assert.That(decalPool.ActiveDecalCount, Is.InRange(2, 6),
                "80 clustered floor impacts across 2 zones must merge cleanly instead of burning primary FIFO slots.");
            Assert.That(decalPool.ActiveDripDecalCount, Is.LessThanOrEqualTo(12),
                "Physical drip splatters must merge nearby instead of thrashing the 36-slot FIFO ring buffer.");
            Assert.That(decalPool.TotalActiveDecals, Is.LessThanOrEqualTo(decalPool.ActiveBudget.TotalMaxActiveDecals));
            Assert.That(decalPool.GetDecalHoldDurationSec(zoneASlot, isDripPool: false), Is.GreaterThanOrEqualTo(120.0f));
            Assert.That(decalPool.GetDecalHoldDurationSec(zoneBSlot, isDripPool: false), Is.GreaterThanOrEqualTo(120.0f));

            // Step growth and confirm radius grew via accumulation and both pools survive 60+ seconds at full alpha.
            for (int f = 0; f < 1200; f++)
                decalPool.StepPools(0.05f); // 60.0s total

            Assert.That(decalPool.GetSlotRadius(zoneASlot), Is.GreaterThan(0.55f),
                "Accumulated floor blood pool A must expand visibly.");
            Assert.That(decalPool.GetSlotRadius(zoneBSlot), Is.GreaterThan(0.55f),
                "Accumulated floor blood pool B must expand visibly.");
            Assert.That(decalPool.GetDecalProjector(zoneASlot).fadeFactor, Is.GreaterThan(0.90f),
                "Floor blood pools must stay fully visible well past 60s instead of vanishing immediately.");
            Assert.That(decalPool.GetDecalProjector(zoneBSlot).fadeFactor, Is.GreaterThan(0.90f));

            // Steady-state GC check while merging additional physical impacts & stepping pools
            decalPool.HandlePhysicalBloodParticleImpact(Vector3.zero, Vector3.up, Vector3.down * 3f, 0.068f, 0.92f);
            decalPool.HandlePhysicalBloodParticleImpact(new Vector3(0.45f, 0f, 0.35f), Vector3.up, Vector3.right * 3f, 0.030f, 0.85f);
            decalPool.StepPools(1f / 60f);

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if ((f & 1) == 0)
                {
                    decalPool.HandlePhysicalBloodParticleImpact(
                        new Vector3(0.15f, 0f, 0.15f), Vector3.up, Vector3.down * 3.5f, 0.068f, 0.92f);
                    decalPool.HandlePhysicalBloodParticleImpact(
                        new Vector3(6.15f, 0f, 0.15f), Vector3.up, Vector3.down * 3.5f, 0.030f, 0.85f);
                }
                decalPool.StepPools(1f / 60f);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Spatial floor blood merging + stepping must allocate 0 B/frame steady-state GC.");
        }

        [UnityTest]
        public IEnumerator ZombieBloodFlow_ZeroInstantMagicFloorPuddle_VisibleStreamSynchronizesWithPhysicalFloorPool()
        {
            LogAssert.NoUnexpectedReceived();
            CreateBunkerCorner();
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();

            if (CoopVfxPoolManager.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopVfxPoolManager.Instance.gameObject);
            var vfxGo = new GameObject("S059_VfxMgr");
            _spawned.Add(vfxGo);
            var vfx = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(null);
            yield return null;

            decalPool.ClearAll();
            sprayPool.ReleaseAll();

            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.CriticalHead,
                HitZoneKind.Head,
                new Vector3(0f, 1.45f, 0f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 50,
                OverclockTier.Tier0);

            Assert.That(decalPool.ActiveDecalCount, Is.EqualTo(0),
                "Hit frame t=0 must NEVER pop an instant magic floor puddle before blood hits the ground.");
            Assert.That(decalPool.ActiveDripDecalCount, Is.EqualTo(0),
                "Hit frame t=0 must NEVER pop instant floor drip decals.");
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0),
                "Legacy VFX quad floor decals must stay disabled when CoopExpandingBloodDecalPool is active.");
            Assert.That(sprayPool.ActivePacketCount, Is.GreaterThan(0));
            Assert.That(sprayPool.BallisticStreamParticleCount, Is.GreaterThan(0),
                "Every ballistic blood burst must emit visible streaming liquid particles.");

            // Attach corpse wound bleed and verify gradual physics-driven growth from small first splash
            var torsoAnchor = new GameObject("TorsoWound");
            torsoAnchor.transform.position = new Vector3(0f, 0.85f, 0f);
            _spawned.Add(torsoAnchor);
            int bleedHandle = sprayPool.AcquireArterialFountain(
                torsoAnchor.transform,
                torsoAnchor.transform.position,
                Vector3.forward + Vector3.down * 0.4f,
                reducedGoreOverride: false,
                durationOverrideSec: 1.2f,
                isCorpseWoundBleed: true);
            Assert.That(bleedHandle, Is.GreaterThanOrEqualTo(0));
            Assert.That(decalPool.ActiveDecalCount, Is.EqualTo(0),
                "Wound bleed start t=0 must not pop an instant floor puddle before blood reaches the floor.");

            float firstRadius = -1f;
            float maxRadius = 0f;
            for (int f = 0; f < 50; f++)
            {
                vfx.StepSimulation(0.04f);
                sprayPool.StepPool(0.04f);
                decalPool.StepPools(0.04f);

                for (int s = 0; s < CoopExpandingBloodDecalPool.DecalPoolCapacity; s++)
                {
                    float r = decalPool.GetSlotRadius(s);
                    if (r > 0f)
                    {
                        if (firstRadius < 0f)
                            firstRadius = r;
                        if (r > maxRadius)
                            maxRadius = r;
                    }
                }
            }

            Assert.That(firstRadius, Is.GreaterThan(0f).And.LessThan(0.25f),
                $"First landing splash must start small rather than popping as a huge lake (was {firstRadius:F3}m).");
            Assert.That(maxRadius, Is.GreaterThan(firstRadius + 0.08f),
                $"Continuous visible blood dripping must gradually expand the floor pool (first={firstRadius:F3}m, max={maxRadius:F3}m).");

            // Steady-state zero-GC check
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 30; f++)
            {
                if (f == 10)
                    sprayPool.SpawnDrippingBloodPacket(new Vector3(0f, 1.2f, 0f), new Vector3(1.5f, 0.2f, 1.5f), 0.055f);
                vfx.StepSimulation(1f / 60f);
                sprayPool.StepPool(1f / 60f);
                decalPool.StepPools(1f / 60f);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Synchronized visual + physical blood stream emission & stepping must allocate 0 B/frame GC.");
        }

        private void CreateBunkerCorner()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.2f);
            wall.transform.localScale = new Vector3(16f, 4f, 0.4f);
            _spawned.Add(wall);

            Physics.SyncTransforms();
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("S059_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopArterialSprayPool CreateSprayPool()
        {
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);

            var go = new GameObject("S059_SprayPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopArterialSprayPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private static void DestroySingletons()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);
            if (CoopExplosiveGoreOrchestrator.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExplosiveGoreOrchestrator.Instance.gameObject);
            if (CoopBallisticGibPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBallisticGibPool.Instance.gameObject);
            if (CoopVfxPoolManager.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopVfxPoolManager.Instance.gameObject);
        }
    }
}
