using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S032D_ViewModel_Vfx_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private CoopVfxPoolManager CreateVfxManager()
        {
            var catalog = Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
            var go = Track(new GameObject("S032D_TestVfxPoolManager"));
            var vfx = go.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(catalog);
            return vfx;
        }

        private GameObject CreateFloor()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "S032D_TestFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            Physics.SyncTransforms();
            return floor;
        }

        private (CoopFirstPersonWeaponGrip grip, CoopWeaponViewModelRig rig, Transform pivot) CreateGripAndRig(string weaponIdValue)
        {
            var root = Track(new GameObject("S032D_PlayerRoot"));
            var pivotGo = new GameObject("WeaponPivot");
            pivotGo.transform.SetParent(root.transform, false);

            var rigGo = new GameObject("WeaponRig");
            rigGo.transform.SetParent(pivotGo.transform, false);
            var rig = rigGo.AddComponent<CoopWeaponViewModelRig>();

            var muzzleGo = new GameObject("MuzzleSocket");
            muzzleGo.transform.SetParent(rigGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.02f, 0.35f);
            rig.MuzzleSocket = muzzleGo.transform;

            var ejectGo = new GameObject("EjectionPort");
            ejectGo.transform.SetParent(rigGo.transform, false);
            ejectGo.transform.localPosition = new Vector3(0.04f, 0.03f, 0.05f);
            rig.EjectionPort = ejectGo.transform;

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var weaponId = new WeaponId(weaponIdValue);
            WeaponBallisticsSpec ballistics = BalanceCatalog.CreateDefaultV2().GetBallistics(weaponId);
            grip.BindRig(rig, weaponId, ballistics, pivotGo.transform);

            return (grip, rig, pivotGo.transform);
        }

        [Test]
        public void MuzzlePointLight_EnforcesLightShadowsNone_AutoDisablesAfter60Ms_AndShutsOffOnSwapAndDisable()
        {
            var (grip, _, _) = CreateGripAndRig("wpn_m870_pump");

            Assert.That(grip.MuzzlePointLight, Is.Not.Null);
            Assert.That(grip.MuzzlePointLight.type, Is.EqualTo(LightType.Point));
            Assert.That(grip.MuzzlePointLight.shadows, Is.EqualTo(LightShadows.None));
            Assert.That(grip.MuzzlePointLight.enabled, Is.False);
            Assert.That(grip.ActiveMuzzleLightIntensity, Is.EqualTo(0f));

            grip.NotifyShotFired(13.5f, 1.0f);
            Assert.That(grip.MuzzlePointLight.enabled, Is.True);
            Assert.That(grip.MuzzlePointLight.shadows, Is.EqualTo(LightShadows.None));
            Assert.That(grip.ActiveMuzzleLightIntensity, Is.GreaterThanOrEqualTo(4.0f));

            for (int i = 0; i < 4; i++)
                grip.StepMuzzleLight(0.015f);

            Assert.That(grip.MuzzlePointLight.enabled, Is.False, "Muzzle PointLight must auto-disable within 0.06s.");
            Assert.That(grip.ActiveMuzzleLightIntensity, Is.EqualTo(0f));

            grip.NotifyShotFired(13.5f, -1.0f);
            Assert.That(grip.MuzzlePointLight.enabled, Is.True);
            grip.OnWeaponSwapped();
            Assert.That(grip.MuzzlePointLight.enabled, Is.False, "Weapon swap must turn off muzzle PointLight immediately.");

            grip.NotifyShotFired(13.5f, 0.5f);
            Assert.That(grip.MuzzlePointLight.enabled, Is.True);
            grip.gameObject.SetActive(false);
            Assert.That(grip.MuzzlePointLight.enabled, Is.False, "OnDisable must turn off muzzle PointLight immediately.");
        }

        [Test]
        public void BoltBlowback_CyclesOver55MsWhenAssigned_AndFailsSilentlyWhenNull()
        {
            var (grip, rig, _) = CreateGripAndRig("wpn_ar556_carbine");

            Assert.DoesNotThrow(() =>
            {
                grip.NotifyShotFired(7.0f, 1.0f);
                rig.StepBoltBlowback(0.016f);
            });
            Assert.That(rig.IsBoltBlowbackActive, Is.False);

            var boltGo = new GameObject("BoltCarrier");
            boltGo.transform.SetParent(rig.transform, false);
            Vector3 restPos = new Vector3(0f, 0.02f, 0.05f);
            boltGo.transform.localPosition = restPos;
            rig.BoltOrSlideTransform = boltGo.transform;

            rig.TriggerBoltBlowback();
            Assert.That(rig.IsBoltBlowbackActive, Is.True);

            rig.StepBoltBlowback(0.016f);
            Assert.That(boltGo.transform.localPosition.z, Is.LessThan(restPos.z - 0.02f));

            rig.StepBoltBlowback(0.045f);
            Assert.That(rig.IsBoltBlowbackActive, Is.False);
            Assert.That(Vector3.Distance(boltGo.transform.localPosition, restPos), Is.LessThan(0.0001f));
        }

        [Test]
        public void CasingEjection_CapsAtMaxCasings_TintsShotgunCrimson_AndBouncesOnFloor()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            var ejectGo = Track(new GameObject("S032D_EjectionPort"));
            ejectGo.transform.position = new Vector3(0.2f, 1.4f, 0.2f);

            var shotgun = new WeaponId("wpn_m870_pump");
            var rifle = new WeaponId("wpn_ar556_carbine");

            vfx.OnWeaponFired(shotgun, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, ejectGo.transform, 1);
            Color shotgunColor = vfx.LastCasingColor;
            Assert.That(shotgunColor.r, Is.GreaterThan(0.6f));
            Assert.That(shotgunColor.g, Is.LessThan(0.2f));

            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, ejectGo.transform, 2);
            Color rifleColor = vfx.LastCasingColor;
            Assert.That(rifleColor.r, Is.GreaterThan(0.7f));
            Assert.That(rifleColor.g, Is.GreaterThan(0.5f));

            for (int i = 0; i < 90; i++)
                vfx.StepSimulation(1f / 60f);

            Assert.That(vfx.CasingFloorBounceCount, Is.GreaterThan(0));
            Transform casing0 = vfx.transform.Find("CasingsPool/Casing_0");
            Assert.That(casing0, Is.Not.Null);
            Assert.That(casing0.position.y, Is.LessThan(0.05f));

            for (int i = 0; i < 70; i++)
                vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, ejectGo.transform, (uint)(i + 10));

            Assert.That(vfx.ActiveCasings, Is.LessThanOrEqualTo(CoopVfxPoolManager.MaxCasings));
        }

        [Test]
        public void MuzzleSmoke_CapsAt24Particles_RespectsAdsAlphaAndLowQualityPreset()
        {
            CoopVfxPoolManager vfx = CreateVfxManager();
            vfx.SetLowQualityPreset(false);
            vfx.SetLocalShooterContext(Vector3.zero, 0f);

            ParticleSystem puffPs = vfx.MuzzleSmokePuffParticleSystem;
            ParticleSystem wispPs = vfx.MuzzleSmokeWispParticleSystem;
            Assert.That(puffPs, Is.Not.Null);
            Assert.That(wispPs, Is.Not.Null);

            AssertFlipbookSmokeEmitter(puffPs, 16, 4, CoopVfxPoolManager.MaxMuzzleSmokePuffParticles);
            AssertFlipbookSmokeEmitter(wispPs, 20, 4, CoopVfxPoolManager.MaxMuzzleSmokeWispParticles);
            Assert.That(puffPs.limitVelocityOverLifetime.enabled, Is.True);
            Assert.That(wispPs.noise.enabled, Is.True);

            var rifle = new WeaponId("wpn_ar556_carbine");
            var shotgun = new WeaponId("wpn_m870_pump");
            var dmr = new WeaponId("wpn_mk14_scout");

            // Single rifle shot (heat == 1) emits Puff only; 2nd rapid shot within 0.9s activates Wisp.
            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 1);
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(1));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(0));

            vfx.StepSimulation(0.08f);
            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 2);
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.GreaterThan(0));

            // Heavy Shotgun and DMR emit both Puff and Wisp on the very first shot.
            vfx.ResetAllPools();
            vfx.OnWeaponFired(shotgun, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 3);
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(1));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(1));

            vfx.ResetAllPools();
            vfx.OnWeaponFired(dmr, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 4);
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(1));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(1));

            vfx.ResetAllPools();
            for (int i = 0; i < 30; i++)
            {
                vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, (uint)(i + 10));
                vfx.StepSimulation(0.05f);
            }

            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.LessThanOrEqualTo(CoopVfxPoolManager.MaxMuzzleSmokePuffParticles));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.LessThanOrEqualTo(CoopVfxPoolManager.MaxMuzzleSmokeWispParticles));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.GreaterThan(0));
            Assert.That(vfx.LastMuzzleSmokePuffAlpha, Is.GreaterThan(0.30f));
            Assert.That(vfx.LastMuzzleSmokeWispAlpha, Is.GreaterThan(0.28f));

            vfx.SetLocalShooterContext(Vector3.zero, 1.0f);
            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 99);
            Assert.That(vfx.LastMuzzleSmokePuffAlpha, Is.LessThanOrEqualTo(0.18f));
            Assert.That(vfx.LastMuzzleSmokeWispAlpha, Is.LessThanOrEqualTo(0.18f));
            Assert.That(vfx.LastMuzzleSmokeAlpha, Is.LessThanOrEqualTo(0.18f));

            // Low preset disables Wisp while keeping lightweight Puff active.
            vfx.SetLowQualityPreset(true);
            vfx.ResetAllPools();
            for (int i = 0; i < 3; i++)
            {
                vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, (uint)(100 + i));
                vfx.StepSimulation(0.05f);
            }
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.GreaterThan(0));
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.LessThanOrEqualTo(CoopVfxPoolManager.MaxMuzzleSmokePuffParticles));

            vfx.SetLowQualityPreset(false);
            vfx.OnWeaponFired(rifle, OverclockTier.Tier0, Vector3.up * 1.4f, Vector3.forward, Vector3.forward * 20f, null, 110);
            vfx.gameObject.SetActive(false);
            Assert.That(vfx.ActiveMuzzleSmokePuffParticles, Is.EqualTo(0));
            Assert.That(vfx.ActiveMuzzleSmokeWispParticles, Is.EqualTo(0));
        }

        private static void AssertFlipbookSmokeEmitter(ParticleSystem ps, int expectedTilesX, int expectedTilesY, int expectedMaxParticles)
        {
            Assert.That(ps.gameObject.layer, Is.EqualTo(2));
            Assert.That(ps.main.maxParticles, Is.LessThanOrEqualTo(24));
            Assert.That(ps.main.maxParticles, Is.EqualTo(expectedMaxParticles));

            var sheet = ps.textureSheetAnimation;
            Assert.That(sheet.enabled, Is.True);
            Assert.That(sheet.numTilesX, Is.EqualTo(expectedTilesX));
            Assert.That(sheet.numTilesY, Is.EqualTo(expectedTilesY));

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Particles/Unlit"));
            Assert.That(renderer.sharedMaterial.IsKeywordEnabled("_FLIPBOOKBLENDING_ON"), Is.True);
            Assert.That(renderer.sharedMaterial.IsKeywordEnabled("_SOFTPARTICLES_ON"), Is.True);

            var streams = new List<ParticleSystemVertexStream>();
            renderer.GetActiveVertexStreams(streams);
            Assert.That(streams, Contains.Item(ParticleSystemVertexStream.UV2));
            Assert.That(streams, Contains.Item(ParticleSystemVertexStream.AnimBlend));
        }

        [Test]
        public void SteadyState_120Shots_AllocatesZeroBytesAcrossGripRigAndVfxPools()
        {
            CreateFloor();
            CoopVfxPoolManager vfx = CreateVfxManager();
            vfx.SetLowQualityPreset(false);

            var (grip, rig, _) = CreateGripAndRig("wpn_ar556_carbine");
            var boltGo = new GameObject("SteadyBolt");
            boltGo.transform.SetParent(rig.transform, false);
            rig.BoltOrSlideTransform = boltGo.transform;

            var rifle = new WeaponId("wpn_ar556_carbine");
            Vector3 muzzle = new Vector3(0f, 1.4f, 0.5f);
            Vector3 dir = Vector3.forward;
            Vector3 end = new Vector3(0f, 1.4f, 20f);

            for (int w = 0; w < 12; w++)
            {
                grip.NotifyShotFired(7.0f, 1.0f);
                vfx.SetLocalShooterContext(new Vector3(1.5f, 0f, 3.0f), 0.2f);
                vfx.OnWeaponFired(rifle, OverclockTier.Tier0, muzzle, dir, end, rig.EjectionPort, (uint)(w + 1));
                for (int t = 0; t < 6; t++)
                {
                    grip.TickPose(1f / 60f, new Vector3(1.5f, 0f, 3.0f), true, false, false, false, false, Vector2.zero);
                    vfx.StepSimulation(1f / 60f);
                }
            }

            vfx.ResetAllPools();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

            for (int shot = 0; shot < 120; shot++)
            {
                float yaw = (shot & 1) == 0 ? 1.35f : -1.35f;
                grip.NotifyShotFired(7.0f, yaw);
                vfx.SetLocalShooterContext(new Vector3(1.5f, 0f, 3.0f), 0.2f);
                vfx.OnWeaponFired(rifle, OverclockTier.Tier0, muzzle, dir, end, rig.EjectionPort, (uint)(shot + 100));

                for (int t = 0; t < 6; t++)
                {
                    grip.TickPose(1f / 60f, new Vector3(1.5f, 0f, 3.0f), true, false, false, false, false, Vector2.zero);
                    vfx.StepSimulation(1f / 60f);
                }
            }

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across 120 shots, got {allocated} B.");
        }
    }
}
