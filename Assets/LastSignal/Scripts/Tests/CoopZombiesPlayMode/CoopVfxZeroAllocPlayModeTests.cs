using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopVfxZeroAllocPlayModeTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();
        private bool _originalGraphicGore;

        [SetUp]
        public void SetUp()
        {
            _originalGraphicGore = ZombieGorePreference.GraphicGoreEnabled;
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();
            if (ZombieGorePreference.GraphicGoreEnabled != _originalGraphicGore)
                ZombieGorePreference.SetGraphicGoreEnabled(_originalGraphicGore);

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _createdObjects.Add(obj);
            return obj;
        }

        private CoopPolygonThemeCatalog CreateCatalog()
        {
            var catalog = Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
            return catalog;
        }

        private CoopVfxPoolManager CreateVfxManager(CoopPolygonThemeCatalog catalog = null)
        {
            var go = Track(new GameObject("TestCoopVfxPoolManager"));
            var vfx = go.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(catalog != null ? catalog : CreateCatalog());
            return vfx;
        }

        private GameObject CreateFloor()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "TestArenaFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            return floor;
        }

        [Test]
        public void PrewarmedPoolCapacities_MatchBalanceCatalogAndS012Specs()
        {
            Assert.That(CoopVfxPoolManager.MaxCasings, Is.EqualTo(48));
            Assert.That(CoopVfxPoolManager.MaxMuzzleTracers, Is.EqualTo(24));
            Assert.That(CoopVfxPoolManager.MaxSparkBursts, Is.EqualTo(32));
            Assert.That(CoopVfxPoolManager.MaxBloodImpacts, Is.EqualTo(32));
            Assert.That(CoopVfxPoolManager.MaxBloodDecals, Is.EqualTo(64));
            Assert.That(CoopVfxPoolManager.MaxSeveredLimbs, Is.EqualTo(24));

            Assert.That(BalanceCatalog.VfxCasingPoolCap, Is.EqualTo(48));
            Assert.That(BalanceCatalog.VfxMuzzleTracerPoolCap, Is.EqualTo(24));
            Assert.That(BalanceCatalog.VfxSparkBurstPoolCap, Is.EqualTo(32));
            Assert.That(BalanceCatalog.VfxBloodBurstPoolCap, Is.EqualTo(32));
            Assert.That(BalanceCatalog.VfxBloodDecalPoolCap, Is.EqualTo(64));
            Assert.That(BalanceCatalog.VfxSeveredLimbPoolCap, Is.EqualTo(24));

            CoopPolygonThemeCatalog catalog = CreateCatalog();
            CoopVfxPoolManager vfx = CreateVfxManager(catalog);
            vfx.Initialize(catalog); // idempotent second call

            Assert.That(vfx.IsInitialized, Is.True);
            Assert.That(vfx.ActiveCasings, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.EqualTo(0));
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));

            Assert.That(vfx.transform.Find("CasingsPool").childCount, Is.EqualTo(48));
            Assert.That(vfx.transform.Find("MuzzleTracersPool").childCount, Is.EqualTo(24));
            Assert.That(vfx.transform.Find("SparkBurstsPool").childCount, Is.EqualTo(32));
            Assert.That(vfx.transform.Find("BloodBurstsPool").childCount, Is.EqualTo(32));
            Assert.That(vfx.transform.Find("BloodDecalsPool").childCount, Is.EqualTo(64));

            Renderer[] renderers = vfx.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(renderers[i].gameObject.layer, Is.EqualTo(2));
            }

            var casingGo = Track(new GameObject("TestLegacyCosmeticCasingPool"));
            var casingPool = casingGo.AddComponent<CosmeticCasingPool>();
            Material brassMat = Track(catalog.CreateRuntimeUnlitMaterial(Color.yellow));
            casingPool.Initialize(brassMat);
            Assert.That(CosmeticCasingPool.DefaultCapacity, Is.EqualTo(48));
            Assert.That(casingPool.Capacity, Is.EqualTo(48));
            Assert.That(casingPool.ActiveCount, Is.EqualTo(0));
            Assert.That(casingPool.TotalEjected, Is.EqualTo(0));
            Assert.That(casingPool.EvictionCount, Is.EqualTo(0));
        }

        [Test]
        public void Spawning100BloodImpacts_EnforcesStrictFifo64DecalCap_AndEvictsOldest()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();

            for (int i = 0; i < 100; i++)
            {
                Vector3 hitPoint = new Vector3((i % 10) * 0.4f, 1.1f, (i / 10) * 0.4f);
                vfx.OnWeaponHitConfirmed(
                    HitFeedbackTier.Body,
                    HitZoneKind.Torso,
                    hitPoint,
                    Vector3.back,
                    isEnvironment: false,
                    spDelta: 10,
                    overclockTier: OverclockTier.Tier0);
                vfx.StepSimulation(0.016f);
            }

            Assert.That(vfx.ActiveBloodDecals, Is.LessThanOrEqualTo(64));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(64));
            Assert.That(vfx.EvictedBloodDecals, Is.GreaterThanOrEqualTo(36));
            Assert.That(vfx.ActiveBloodImpacts, Is.LessThanOrEqualTo(32));
        }

        [Test]
        public void ReducedGoreMode_SwapsBloodToDust_SpawnsZeroDecals_AndClearsActiveBloodMidMatch()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            CoopVfxBridge bridge = vfx.gameObject.AddComponent<CoopVfxBridge>();
            bridge.Configure(vfx);

            for (int i = 0; i < 5; i++)
            {
                vfx.OnWeaponHitConfirmed(
                    HitFeedbackTier.CriticalHead,
                    HitZoneKind.Head,
                    new Vector3(i * 0.5f, 1.4f, 2f),
                    Vector3.back,
                    isEnvironment: false,
                    spDelta: 100,
                    overclockTier: OverclockTier.Tier0);
            }

            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(5));
            Assert.That(vfx.LastImpactUsedReducedGoreDust, Is.False);
            Assert.That(ZombieGorePreference.GraphicGoreEnabled, Is.True);

            CoopGoreSettings.SetReducedGore(true);

            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(ZombieGorePreference.GraphicGoreEnabled, Is.False);

            for (int i = 0; i < 10; i++)
            {
                vfx.OnWeaponHitConfirmed(
                    HitFeedbackTier.Body,
                    HitZoneKind.Torso,
                    new Vector3(i * 0.4f, 1.0f, 3f),
                    Vector3.back,
                    isEnvironment: false,
                    spDelta: 10,
                    overclockTier: OverclockTier.Tier0);
            }

            Assert.That(vfx.LastImpactUsedReducedGoreDust, Is.True);
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.GreaterThan(0));

            bridge.ResetAllVfxSessions();
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));
        }

        [Test]
        public void ArmorDeflectAndOverclockTiers_EmitDistinctRicochetSparksAndTracers()
        {
            CoopVfxPoolManager vfx = CreateVfxManager();
            var ejectionGo = Track(new GameObject("EjectionPort"));
            ejectionGo.transform.position = new Vector3(0.2f, 1.4f, 0.3f);

            var rifle = new WeaponId("wpn_ar556_carbine");
            var arc = new WeaponId("wpn_arc_disruptor");

            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 20f), ejectionGo.transform, 1);
            Color tier0Color = vfx.LastTracerColor;

            vfx.OnWeaponFired(rifle, OverclockTier.Tier1, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 20f), ejectionGo.transform, 2);
            Color tier1Color = vfx.LastTracerColor;

            vfx.OnWeaponFired(rifle, OverclockTier.Tier2, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 20f), ejectionGo.transform, 3);
            Color tier2Color = vfx.LastTracerColor;

            vfx.OnWeaponFired(rifle, OverclockTier.Tier3, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 20f), ejectionGo.transform, 4);
            Color tier3Color = vfx.LastTracerColor;

            vfx.OnWeaponFired(arc, OverclockTier.Tier0, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 20f), ejectionGo.transform, 5);
            Color arcColor = vfx.LastTracerColor;

            Assert.That(tier1Color, Is.Not.EqualTo(tier0Color));
            Assert.That(tier2Color, Is.Not.EqualTo(tier0Color));
            Assert.That(tier3Color, Is.Not.EqualTo(tier0Color));
            Assert.That(arcColor, Is.Not.EqualTo(tier0Color));
            Assert.That(tier1Color.r, Is.EqualTo(0.753f).Within(0.01f));
            Assert.That(tier1Color.b, Is.EqualTo(0.898f).Within(0.01f));
            Assert.That(arcColor.b, Is.GreaterThan(0.9f));

            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.ArmorDeflect,
                HitZoneKind.ArmorVest,
                new Vector3(0f, 1.2f, 5f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 0,
                overclockTier: OverclockTier.Tier0);

            Assert.That(vfx.LastSparkWasArmorRicochet, Is.True);
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(1));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));

            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.None,
                HitZoneKind.Torso,
                new Vector3(1f, 1.2f, 5f),
                Vector3.back,
                isEnvironment: true,
                spDelta: 0,
                overclockTier: OverclockTier.Tier0);

            Assert.That(vfx.LastSparkWasArmorRicochet, Is.False);
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(2));
        }

        [Test]
        public void SteadyState_60SecondsFullAuto600ShotsAnd3600Ticks_AllocatesZeroBytes()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            var ejectionGo = Track(new GameObject("SteadyStateEjectionPort"));
            Transform ejectionPort = ejectionGo.transform;
            ejectionPort.position = new Vector3(0.18f, 1.35f, 0.25f);

            var weapon = new WeaponId("wpn_ar556_carbine");
            Vector3 muzzle = new Vector3(0f, 1.4f, 0.5f);
            Vector3 dir = Vector3.forward;
            Vector3 end = new Vector3(0f, 1.4f, 12f);
            Vector3 hitPos = new Vector3(0f, 1.1f, 6f);
            Vector3 hitNormal = Vector3.back;

            // Warmup all code paths before measuring steady-state GC.
            for (int w = 0; w < 12; w++)
            {
                vfx.OnWeaponFired(weapon, OverclockTier.Tier1, muzzle, dir, end, ejectionPort, (uint)(w + 1));
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, hitPos, hitNormal, false, 10, OverclockTier.Tier1);
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.ArmorDeflect, HitZoneKind.ArmorVest, hitPos, hitNormal, false, 0, OverclockTier.Tier1);
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.None, HitZoneKind.Torso, hitPos, hitNormal, true, 0, OverclockTier.Tier1);
                vfx.StepSimulation(1f / 60f);
            }
            vfx.ResetAllPools();

            const float dt = 1f / 60f;
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

            for (int tick = 0; tick < 3600; tick++)
            {
                if (tick % 6 == 0)
                {
                    vfx.OnWeaponFired(weapon, OverclockTier.Tier1, muzzle, dir, end, ejectionPort, (uint)(tick + 1));
                    int mod = (tick / 6) % 3;
                    if (mod == 0)
                        vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, hitPos, hitNormal, false, 10, OverclockTier.Tier1);
                    else if (mod == 1)
                        vfx.OnWeaponHitConfirmed(HitFeedbackTier.ArmorDeflect, HitZoneKind.ArmorVest, hitPos, hitNormal, false, 0, OverclockTier.Tier1);
                    else
                        vfx.OnWeaponHitConfirmed(HitFeedbackTier.None, HitZoneKind.Torso, hitPos, hitNormal, true, 0, OverclockTier.Tier1);
                }

                vfx.StepSimulation(dt);
            }

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across 600 shots + 3600 ticks, got {allocated} B.");
        }

        [Test]
        public void ResetAllPools_AndDisableReenable_ZeroAllActiveCountsWithZeroLeakedChildren()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            int rootChildCount = vfx.transform.childCount;
            int totalHierarchyCount = vfx.GetComponentsInChildren<Transform>(true).Length;

            var weapon = new WeaponId("wpn_m9_9mm");
            vfx.OnWeaponFired(weapon, OverclockTier.Tier0, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 10f), null, 1);
            vfx.OnWeaponFired(weapon, OverclockTier.Tier0, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 10f), null, 2);
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, new Vector3(0f, 1f, 5f), Vector3.back, false, 10, OverclockTier.Tier0);
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.ArmorDeflect, HitZoneKind.ArmorVest, new Vector3(1f, 1f, 5f), Vector3.back, false, 0, OverclockTier.Tier0);

            Assert.That(vfx.ActiveCasings, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.GreaterThan(0));
            Assert.That(vfx.ActiveSparkBursts, Is.GreaterThan(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.GreaterThan(0));
            Assert.That(vfx.ActiveBloodDecals, Is.GreaterThan(0));

            vfx.ResetAllPools();

            Assert.That(vfx.ActiveCasings, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));
            Assert.That(vfx.transform.childCount, Is.EqualTo(rootChildCount));
            Assert.That(vfx.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(totalHierarchyCount));

            vfx.OnWeaponFired(weapon, OverclockTier.Tier2, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 10f), null, 3);
            vfx.OnWeaponFired(weapon, OverclockTier.Tier2, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 10f), null, 4);
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, new Vector3(0f, 1f, 5f), Vector3.back, false, 10, OverclockTier.Tier2);

            vfx.gameObject.SetActive(false);

            Assert.That(vfx.ActiveCasings, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));

            vfx.gameObject.SetActive(true);
            Assert.That(vfx.transform.childCount, Is.EqualTo(rootChildCount));
            Assert.That(vfx.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(totalHierarchyCount));
        }

        [Test]
        public void DecalsAndCasings_IgnoreCoopZombieHitboxAndCharacterController_AndLandOnFloor()
        {
            CreateFloor();

            // Zombie hitbox collider placed directly beneath both decal probe and casing drop trajectory.
            var zombieGo = Track(new GameObject("TestZombieRoot"));
            zombieGo.transform.position = new Vector3(0f, 1.0f, 4f);
            var zombieColliderGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            zombieColliderGo.name = "ZombieTorsoHitbox";
            zombieColliderGo.transform.SetParent(zombieGo.transform, false);
            zombieColliderGo.transform.localScale = new Vector3(3f, 1.4f, 3f);
            zombieColliderGo.AddComponent<CoopZombieHitbox>();

            // Child collider beneath a parent CoopZombieHitbox to verify parent walk exclusion too.
            var childColliderGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            childColliderGo.name = "ZombieArmorChildCollider";
            childColliderGo.transform.SetParent(zombieColliderGo.transform, false);
            childColliderGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            childColliderGo.transform.localScale = new Vector3(1.1f, 0.4f, 1.1f);

            // Player CharacterController at a second test location.
            var playerGo = Track(new GameObject("TestPlayerCC"));
            playerGo.transform.position = new Vector3(6f, 1.0f, 4f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.6f;

            Physics.SyncTransforms();

            CoopVfxPoolManager vfx = CreateVfxManager();

            // 1. Blood decal probe directly above zombie hitbox must pass through to floor (y ~ 0.008).
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.Body,
                HitZoneKind.Torso,
                new Vector3(0f, 1.6f, 4f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 10,
                overclockTier: OverclockTier.Tier0);

            Transform decalTransform = vfx.transform.Find("BloodDecalsPool/BloodDecal_0");
            Assert.That(decalTransform, Is.Not.Null);
            Assert.That(decalTransform.gameObject.activeSelf, Is.True);
            Assert.That(decalTransform.position.y, Is.LessThan(0.05f), "Decal stuck on zombie hitbox instead of floor.");

            // 2. Casing falling directly through zombie hitbox must pass through and settle on floor.
            var ejectionGo = Track(new GameObject("CasingOverZombieEjection"));
            ejectionGo.transform.position = new Vector3(0f, 2.1f, 4f);
            vfx.OnWeaponFired(
                new WeaponId("wpn_ar556_carbine"),
                OverclockTier.Tier0,
                new Vector3(0f, 2.1f, 4f),
                Vector3.forward,
                new Vector3(0f, 2.1f, 20f),
                ejectionGo.transform,
                1);

            for (int i = 0; i < 120; i++)
                vfx.StepSimulation(1f / 60f);

            Transform casingTransform = vfx.transform.Find("CasingsPool/Casing_0");
            Assert.That(casingTransform, Is.Not.Null);
            Assert.That(casingTransform.position.y, Is.LessThan(0.05f), "Casing settled on zombie hitbox instead of floor.");

            // 3. Blood decal probe directly above CharacterController must also ignore CharacterController.
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.Body,
                HitZoneKind.Torso,
                new Vector3(6f, 1.5f, 4f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 10,
                overclockTier: OverclockTier.Tier0);

            Transform decalOverPlayer = vfx.transform.Find("BloodDecalsPool/BloodDecal_1");
            Assert.That(decalOverPlayer, Is.Not.Null);
            Assert.That(decalOverPlayer.position.y, Is.LessThan(0.05f), "Decal stuck on CharacterController instead of floor.");
        }

        [Test]
        public void SafeLookRotation_OnVerticalNormals_ProducesZeroWarnings()
        {
            var capturedWarningsAndErrors = new List<string>();
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Warning || type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
                    capturedWarningsAndErrors.Add($"{type}: {condition}");
            }

            Application.logMessageReceived += OnLog;
            try
            {
                Quaternion upRot = CoopVfxPoolManager.SafeLookRotation(Vector3.up);
                Quaternion downRot = CoopVfxPoolManager.SafeLookRotation(Vector3.down);
                Quaternion zeroRot = CoopVfxPoolManager.SafeLookRotation(Vector3.zero);

                Assert.That(float.IsFinite(upRot.x) && float.IsFinite(upRot.y) && float.IsFinite(upRot.z) && float.IsFinite(upRot.w), Is.True);
                Assert.That(float.IsFinite(downRot.x) && float.IsFinite(downRot.y) && float.IsFinite(downRot.z) && float.IsFinite(downRot.w), Is.True);
                Assert.That(zeroRot, Is.EqualTo(Quaternion.identity));
                Assert.That(Vector3.Dot(upRot * Vector3.forward, Vector3.up), Is.GreaterThan(0.99f));
                Assert.That(Vector3.Dot(downRot * Vector3.forward, Vector3.down), Is.GreaterThan(0.99f));

                CreateFloor();
                CoopVfxPoolManager vfx = CreateVfxManager();
                vfx.OnWeaponFired(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, Vector3.one, Vector3.up, Vector3.one + Vector3.up * 5f, null, 1);
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, Vector3.one, Vector3.up, false, 10, OverclockTier.Tier0);
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, Vector3.one, Vector3.down, false, 10, OverclockTier.Tier0);
                CoopGoreSettings.SetReducedGore(true);
                vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, Vector3.one, Vector3.up, false, 10, OverclockTier.Tier0);

                Assert.That(capturedWarningsAndErrors, Is.Empty, $"Unexpected warnings/errors: {string.Join(" | ", capturedWarningsAndErrors)}");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        [Test]
        public void SeveredLimbPool_RespectsMax24FifoCap_EvictsOldest_AndResetsCleanly()
        {
            CoopVfxPoolManager vfx = CreateVfxManager();
            var limbs = new GameObject[30];
            for (int i = 0; i < limbs.Length; i++)
            {
                limbs[i] = Track(new GameObject($"TestSeveredLimb_{i}"));
                limbs[i].SetActive(false);
            }

            for (int i = 0; i < limbs.Length; i++)
            {
                bool registered = vfx.RegisterSeveredLimbSlot(limbs[i]);
                Assert.That(registered, Is.True);
            }

            Assert.That(vfx.ActiveSeveredLimbCount, Is.EqualTo(CoopVfxPoolManager.MaxSeveredLimbs));
            Assert.That(CoopVfxPoolManager.MaxSeveredLimbs, Is.EqualTo(24));
            Assert.That(vfx.EvictedSeveredLimbs, Is.EqualTo(6));

            for (int i = 0; i < 6; i++)
                Assert.That(limbs[i].activeSelf, Is.False, $"Limb {i} should have been evicted.");
            for (int i = 6; i < 30; i++)
                Assert.That(limbs[i].activeSelf, Is.True, $"Limb {i} should remain active.");

            Assert.That(vfx.EvictOldestSeveredLimb(), Is.True);
            Assert.That(vfx.ActiveSeveredLimbCount, Is.EqualTo(23));
            Assert.That(limbs[6].activeSelf, Is.False);

            vfx.ResetAllPools();
            Assert.That(vfx.ActiveSeveredLimbCount, Is.EqualTo(0));
            for (int i = 0; i < limbs.Length; i++)
                Assert.That(limbs[i].activeSelf, Is.False);
        }

        [Test]
        public void CoopVfxBridge_ImplementsICoopVfxSessionResettable_AndSyncsPlayerPrefsRefresh()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            CoopVfxBridge bridge = vfx.gameObject.AddComponent<CoopVfxBridge>();
            bridge.Configure(vfx);

            Assert.That(bridge, Is.InstanceOf<ICoopVfxSessionResettable>());
            var resettable = (ICoopVfxSessionResettable)bridge;

            var limb = Track(new GameObject("ResettableSeveredLimb"));
            limb.SetActive(false);

            vfx.OnWeaponFired(new WeaponId("wpn_ar556_carbine"), OverclockTier.Tier0, Vector3.up, Vector3.forward, new Vector3(0f, 1f, 10f), null, 1);
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, new Vector3(0f, 1f, 5f), Vector3.back, false, 10, OverclockTier.Tier0);
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.ArmorDeflect, HitZoneKind.ArmorVest, new Vector3(1f, 1f, 5f), Vector3.back, false, 0, OverclockTier.Tier0);
            vfx.RegisterSeveredLimbSlot(limb);

            Assert.That(vfx.ActiveCasings, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.GreaterThan(0));
            Assert.That(vfx.ActiveSparkBursts, Is.GreaterThan(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.GreaterThan(0));
            Assert.That(vfx.ActiveBloodDecals, Is.GreaterThan(0));
            Assert.That(vfx.ActiveSeveredLimbCount, Is.EqualTo(1));

            resettable.ResetAllVfxSessions();

            Assert.That(vfx.ActiveCasings, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleTracers, Is.EqualTo(0));
            Assert.That(vfx.ActiveSparkBursts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodImpacts, Is.EqualTo(0));
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(0));
            Assert.That(vfx.ActiveSeveredLimbCount, Is.EqualTo(0));
            Assert.That(limb.activeSelf, Is.False);

            // Simulate ZombieGorePreference writing PlayerPrefs while no CoopVfxBridge is active.
            bridge.enabled = false;
            ZombieGorePreference.SetGraphicGoreEnabled(false);
            CoopGoreSettings.RefreshFromPlayerPrefs();
            Assert.That(CoopGoreSettings.ReducedGoreEnabled, Is.True);
        }

        [Test]
        public void Update_DoesNotDoubleStepSimulatedTime_OnManualStepSimulationFrame()
        {
            CoopVfxPoolManager vfx = CreateVfxManager();
            MethodInfo updateMethod = typeof(CoopVfxPoolManager).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(updateMethod, Is.Not.Null);

            float startTime = vfx.SimulatedTime;
            vfx.StepSimulation(0.05f);
            float afterManualStep = vfx.SimulatedTime;
            Assert.That(afterManualStep, Is.EqualTo(startTime + 0.05f).Within(0.0001f));

            // Invoking Update() during the same Time.frameCount must be a no-op.
            updateMethod.Invoke(vfx, null);
            Assert.That(vfx.SimulatedTime, Is.EqualTo(afterManualStep).Within(0.000001f));
        }
    }
}
