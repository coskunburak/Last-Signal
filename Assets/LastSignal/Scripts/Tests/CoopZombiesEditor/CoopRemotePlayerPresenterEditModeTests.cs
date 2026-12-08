using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopRemotePlayerPresenterEditModeTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private CoopRemotePlayerPresenter CreatePresenter(byte slot = 2)
        {
            var go = new GameObject($"S024_EditPresenter_P{slot}");
            _createdObjects.Add(go);

            var presenter = go.AddComponent<CoopRemotePlayerPresenter>();
            presenter.Initialize(slot);
            return presenter;
        }

        [Test]
        public void S024_CoopRemotePlayerPresenter_MatchesAuthoritativeContract()
        {
            Type presenterType = typeof(CoopRemotePlayerPresenter);
            Assert.IsTrue(presenterType.IsPublic, "CoopRemotePlayerPresenter must be public.");
            Assert.IsTrue(presenterType.IsSealed, "CoopRemotePlayerPresenter must be sealed.");
            Assert.IsTrue(typeof(MonoBehaviour).IsAssignableFrom(presenterType), "CoopRemotePlayerPresenter must inherit from MonoBehaviour.");

            MethodInfo pushMethod = presenterType.GetMethod(
                nameof(CoopRemotePlayerPresenter.PushSnapshot),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[]
                {
                    typeof(uint),
                    typeof(PlayerSnapshotEntry).MakeByRefType()
                },
                modifiers: null);

            Assert.IsNotNull(
                pushMethod,
                "CoopRemotePlayerPresenter must declare public void PushSnapshot(uint tick, in PlayerSnapshotEntry entry).");
            Assert.AreEqual(typeof(void), pushMethod.ReturnType);

            MethodInfo interpolateMethod = presenterType.GetMethod(
                nameof(CoopRemotePlayerPresenter.Interpolate),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[] { typeof(double) },
                modifiers: null);

            Assert.IsNotNull(
                interpolateMethod,
                "CoopRemotePlayerPresenter must declare public void Interpolate(double renderTime).");
            Assert.AreEqual(typeof(void), interpolateMethod.ReturnType);
        }

        [Test]
        public void Presenter_InterpolatesPositionYawPitchAndUpperBodyAimSmoothly()
        {
            CoopRemotePlayerPresenter presenter = CreatePresenter(slot: 2);
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            Assert.AreEqual(0.100, presenter.InterpolationDelaySeconds, 1e-9);

            // Push 30Hz ticks 10..13 with shortest-arc yaw wraparound (350 -> 10 deg across ticks 11..12).
            var e10 = new PlayerSnapshotEntry(2, new Vec3(0.0f, 0.0f, 0.0f), 330f, -20f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            var e11 = new PlayerSnapshotEntry(2, new Vec3(1.0f, 0.2f, 2.0f), 350f, -10f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            var e12 = new PlayerSnapshotEntry(2, new Vec3(1.3f, 0.4f, 1.85f), 10f, 20f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            var e13 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, 30f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);

            presenter.PushSnapshot(10u, in e10);
            presenter.PushSnapshot(11u, in e11);
            presenter.PushSnapshot(12u, in e12);
            presenter.PushSnapshot(13u, in e13);
            Assert.AreEqual(4L, presenter.TotalSnapshotsPushed);

            double tick11Time = 11u * dt;

            // Quarter sample (alpha = 0.25): yaw 350 -> 10 => 355 deg
            presenter.Interpolate(tick11Time + 0.100 + 0.25 * dt);
            Assert.IsTrue(presenter.HasInterpolatedState);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(355f, presenter.CurrentAppliedYawDeg)), 0.05f);

            // Midpoint sample (alpha = 0.50): position=(1.15, 0.30, 1.925), yaw=0 deg (NOT 180), pitch=+5 deg
            presenter.Interpolate(tick11Time + 0.100 + 0.50 * dt);
            Vector3 pos = presenter.transform.position;
            Assert.AreEqual(1.15f, pos.x, 0.002f);
            Assert.AreEqual(0.30f, pos.y, 0.002f);
            Assert.AreEqual(1.925f, pos.z, 0.002f);

            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(0f, presenter.CurrentAppliedYawDeg)), 0.05f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(0f, presenter.transform.eulerAngles.y)), 0.05f);
            Assert.AreEqual(5.0f, presenter.CurrentAppliedPitchDeg, 0.02f);
            Assert.AreEqual(5.0f / CoopPlayerAnimationMapper.DefaultMaxAimPitchDegrees, presenter.CurrentAimPitchNormalized, 0.002f);

            Transform upperAimPivot = presenter.transform.Find("VisualRoot/UpperBodyAimPivot");
            Assert.IsNotNull(upperAimPivot);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(5.0f, upperAimPivot.localEulerAngles.x)), 0.05f);

            // Three-quarter sample (alpha = 0.75): yaw 350 -> 10 => 5 deg
            presenter.Interpolate(tick11Time + 0.100 + 0.75 * dt);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(5f, presenter.CurrentAppliedYawDeg)), 0.05f);

            // Extreme pitch clamping & normalization check (+90 deg -> clamped to +75 deg on aim pivot, normalized 1.0)
            var e14 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, 90f, PlayerSnapshotStance.Standing, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            var e15 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, 90f, PlayerSnapshotStance.Standing, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            presenter.PushSnapshot(14u, in e14);
            presenter.PushSnapshot(15u, in e15);

            presenter.Interpolate(14u * dt + 0.100);
            Assert.AreEqual(90f, presenter.CurrentAppliedPitchDeg, 0.05f);
            Assert.AreEqual(1.0f, presenter.CurrentAimPitchNormalized, 0.001f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(75f, upperAimPivot.localEulerAngles.x)), 0.05f);

            // Negative extreme pitch (-90 deg -> clamped to -75 deg on aim pivot, normalized -1.0)
            var e16 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, -90f, PlayerSnapshotStance.Standing, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            var e17 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, -90f, PlayerSnapshotStance.Standing, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            presenter.PushSnapshot(16u, in e16);
            presenter.PushSnapshot(17u, in e17);

            presenter.Interpolate(16u * dt + 0.100);
            Assert.AreEqual(-90f, presenter.CurrentAppliedPitchDeg, 0.05f);
            Assert.AreEqual(-1.0f, presenter.CurrentAimPitchNormalized, 0.001f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(-75f, upperAimPivot.localEulerAngles.x)), 0.05f);
        }

        [Test]
        public void Presenter_SyncsAllPlayerFlagsAndCrouchDownedPostures()
        {
            CoopRemotePlayerPresenter presenter = CreatePresenter(slot: 3);
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;

            Transform visualRoot = presenter.transform.Find("VisualRoot");
            Transform weaponSocket = presenter.transform.Find("VisualRoot/UpperBodyAimPivot/RightHandWeaponSocket");
            Renderer chestRenderer = presenter.transform.Find("VisualRoot/UpperBodyAimPivot/Chest")?.GetComponent<Renderer>();
            Assert.IsNotNull(visualRoot);
            Assert.IsNotNull(weaponSocket);
            Assert.IsNotNull(chestRenderer);

            // 1) Standing + Flashlight + Ads + Reloading
            var standingEntry = new PlayerSnapshotEntry(
                3,
                new Vec3(1f, 0f, 1f),
                0f,
                10f,
                PlayerSnapshotStance.Standing,
                2,
                OverclockTier.Tier0,
                PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Reloading);
            presenter.PushSnapshot(1u, in standingEntry);
            presenter.PushSnapshot(2u, in standingEntry);
            presenter.Interpolate(2u * dt + 0.100);

            Assert.IsTrue(presenter.CurrentState.IsFlashlightOn);
            Assert.IsTrue(presenter.CurrentState.IsAiming);
            Assert.IsTrue(presenter.CurrentState.IsReloading);
            Assert.IsFalse(presenter.CurrentState.IsCrouching);
            Assert.IsFalse(presenter.CurrentState.IsDowned);
            Assert.IsFalse(presenter.CurrentState.IsDead);
            Assert.IsTrue(presenter.IsFlashlightActive);
            Assert.AreEqual(CoopSoldierPosture.Standing, presenter.AnimatorDriver.LastAppliedState.Posture);
            Assert.IsTrue(presenter.AnimatorDriver.LastAppliedState.IsAiming);
            Assert.IsTrue(presenter.AnimatorDriver.LastAppliedState.IsReloading);
            Assert.AreEqual(0f, visualRoot.localPosition.y, 0.001f);
            Vector3 adsSocketPos = weaponSocket.localPosition;
            Assert.Less(adsSocketPos.x, 0.15f, "ADS socket should shift toward center.");

            // 2) Crouching posture (no Ads -> hip socket)
            var crouchEntry = new PlayerSnapshotEntry(
                3,
                new Vec3(1f, 0f, 1f),
                0f,
                0f,
                PlayerSnapshotStance.Crouching,
                2,
                OverclockTier.Tier0,
                PlayerSnapshotFlags.None);
            presenter.PushSnapshot(3u, in crouchEntry);
            presenter.PushSnapshot(4u, in crouchEntry);
            presenter.Interpolate(4u * dt + 0.100);

            Assert.IsTrue(presenter.CurrentState.IsCrouching);
            Assert.IsFalse(presenter.IsFlashlightActive);
            Assert.AreEqual(CoopSoldierPosture.Crouching, presenter.AnimatorDriver.LastAppliedState.Posture);
            Assert.IsTrue(presenter.AnimatorDriver.LastAppliedState.IsCrouching);
            Assert.AreEqual(-0.42f, visualRoot.localPosition.y, 0.01f);
            Assert.Greater(weaponSocket.localPosition.x, 0.20f, "Hip socket should restore when not aiming.");

            // 3) Bleeding + ReducedGoreEnabled false vs true visual parity
            CoopGoreSettings.SetReducedGore(false, persist: false);
            var bleedEntry = new PlayerSnapshotEntry(
                3,
                new Vec3(1f, 0f, 1f),
                0f,
                0f,
                PlayerSnapshotStance.Standing,
                2,
                OverclockTier.Tier0,
                PlayerSnapshotFlags.Bleeding);
            presenter.PushSnapshot(5u, in bleedEntry);
            presenter.PushSnapshot(6u, in bleedEntry);
            presenter.Interpolate(6u * dt + 0.100);

            Assert.IsTrue(presenter.CurrentState.IsBleeding);
            Assert.IsTrue(presenter.AnimatorDriver.LastAppliedState.IsBleeding);
            var mpb = new MaterialPropertyBlock();
            Assert.IsTrue(chestRenderer.HasPropertyBlock());
            chestRenderer.GetPropertyBlock(mpb);
            Color crimsonEmission = mpb.GetColor("_EmissionColor");
            Assert.Greater(crimsonEmission.r, crimsonEmission.g * 2.5f, "Standard gore bleeding pulse must be crimson.");

            // Flip ReducedGoreEnabled -> true: same bleeding gameplay state, amber-gold accessible tint
            CoopGoreSettings.SetReducedGore(true, persist: false);
            presenter.PushSnapshot(7u, in bleedEntry);
            presenter.Interpolate(7u * dt + 0.100);
            Assert.IsTrue(presenter.CurrentState.IsBleeding);
            Assert.IsTrue(presenter.AnimatorDriver.LastAppliedState.IsBleeding);
            chestRenderer.GetPropertyBlock(mpb);
            Color amberEmission = mpb.GetColor("_EmissionColor");
            Assert.Greater(amberEmission.g, crimsonEmission.g * 2.0f, "Reduced Gore bleeding pulse must swap crimson for high-visibility amber.");
            Assert.Greater(amberEmission.g, amberEmission.b * 2.0f);

            // 4) Downed posture
            var downedEntry = new PlayerSnapshotEntry(
                3,
                new Vec3(1f, 0f, 1f),
                0f,
                25f,
                PlayerSnapshotStance.Standing,
                2,
                OverclockTier.Tier0,
                PlayerSnapshotFlags.Downed | PlayerSnapshotFlags.Bleeding | PlayerSnapshotFlags.Flashlight);
            presenter.PushSnapshot(8u, in downedEntry);
            presenter.PushSnapshot(9u, in downedEntry);
            presenter.Interpolate(9u * dt + 0.100);

            Assert.IsTrue(presenter.CurrentState.IsDowned);
            Assert.IsFalse(presenter.CurrentState.IsDead);
            Assert.IsTrue(presenter.IsFlashlightActive, "Downed teammates retain flashlight.");
            Assert.AreEqual(CoopSoldierPosture.DownedProne, presenter.AnimatorDriver.LastAppliedState.Posture);
            Assert.AreEqual(-0.75f, visualRoot.localPosition.y, 0.01f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(72f, visualRoot.localEulerAngles.x)), 0.5f);

            // 5) Dead posture (Downed + Airborne) -> flashlight, bleeding, ads, reloading all suppressed
            var deadEntry = new PlayerSnapshotEntry(
                3,
                new Vec3(1f, 0f, 1f),
                0f,
                0f,
                PlayerSnapshotStance.Airborne,
                2,
                OverclockTier.Tier0,
                PlayerSnapshotFlags.Downed | PlayerSnapshotFlags.Bleeding | PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Reloading);
            presenter.PushSnapshot(10u, in deadEntry);
            presenter.PushSnapshot(11u, in deadEntry);
            presenter.Interpolate(11u * dt + 0.100);

            Assert.IsTrue(presenter.CurrentState.IsDead);
            Assert.IsFalse(presenter.CurrentState.IsBleeding);
            Assert.IsFalse(presenter.CurrentState.IsAiming);
            Assert.IsFalse(presenter.CurrentState.IsReloading);
            Assert.IsFalse(presenter.IsFlashlightActive, "Dead player flashlight must turn off.");
            Assert.AreEqual(CoopSoldierPosture.Dead, presenter.AnimatorDriver.LastAppliedState.Posture);
            Assert.AreEqual(-0.85f, visualRoot.localPosition.y, 0.01f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(88f, visualRoot.localEulerAngles.x)), 0.5f);
        }

        [Test]
        public void Presenter_SwapsAll7WeaponsAndAppliesOverclockTier0To3Visuals()
        {
            CoopRemotePlayerPresenter presenter = CreatePresenter(slot: 2);
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            uint tick = 1u;
            var mpb = new MaterialPropertyBlock();

            Assert.AreEqual(7, CoopWeaponIndexMap.WeaponCount);

            for (byte w = 0; w < CoopWeaponIndexMap.WeaponCount; w++)
            {
                WeaponId expectedWeapon = CoopWeaponIndexMap.FromByte(w);
                bool isWonder = string.Equals(expectedWeapon.Value, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase);
                Color prevTierEmission = Color.black;

                for (int t = 0; t <= 3; t++)
                {
                    var tier = (OverclockTier)t;
                    var entry = new PlayerSnapshotEntry(
                        2,
                        new Vec3(0f, 0f, 0f),
                        45f,
                        0f,
                        PlayerSnapshotStance.Standing,
                        w,
                        tier,
                        PlayerSnapshotFlags.None);

                    tick++;
                    presenter.PushSnapshot(tick, in entry);
                    tick++;
                    presenter.PushSnapshot(tick, in entry);
                    presenter.Interpolate(tick * dt + 0.100);

                    Assert.AreEqual(w, presenter.ActiveWeaponIndex);
                    Assert.AreEqual(expectedWeapon, presenter.ActiveWeaponId);
                    Assert.AreEqual(tier, presenter.ActiveOverclockTier);
                    Assert.IsNotNull(presenter.ActiveWeaponObject);
                    Assert.IsTrue(presenter.ActiveWeaponObject.activeSelf);
                    Assert.IsNotNull(presenter.ActiveWeaponMuzzleSocket);

                    // Verify Layer 0 and disabled/zero colliders across entire weapon hierarchy
                    Transform[] allTransforms = presenter.ActiveWeaponObject.GetComponentsInChildren<Transform>(true);
                    for (int k = 0; k < allTransforms.Length; k++)
                        Assert.AreEqual(0, allTransforms[k].gameObject.layer, $"Weapon {expectedWeapon.Value} must reside on Layer 0.");

                    Collider[] colliders = presenter.ActiveWeaponObject.GetComponentsInChildren<Collider>(true);
                    for (int k = 0; k < colliders.Length; k++)
                        Assert.IsFalse(colliders[k].enabled, $"Weapon {expectedWeapon.Value} colliders must be disabled.");

                    Renderer[] renderers = presenter.ActiveWeaponObject.GetComponentsInChildren<Renderer>(true);
                    Assert.Greater(renderers.Length, 0);

                    for (int k = 0; k < renderers.Length; k++)
                    {
                        Renderer r = renderers[k];
                        Assert.AreEqual(ShadowCastingMode.On, r.shadowCastingMode, $"Weapon {expectedWeapon.Value} must cast 3P shadows.");

                        Material shared = r.sharedMaterial;
                        Assert.IsNotNull(shared);
                        Color sharedBaseBefore = shared.HasProperty("_BaseColor") ? shared.GetColor("_BaseColor") : Color.clear;

                        if (tier == OverclockTier.Tier0 && !isWonder)
                        {
                            Assert.IsFalse(r.HasPropertyBlock(), $"{expectedWeapon.Value} Tier0 should clear MaterialPropertyBlock.");
                        }
                        else
                        {
                            Assert.IsTrue(r.HasPropertyBlock(), $"{expectedWeapon.Value} {tier} must apply MaterialPropertyBlock.");
                            r.GetPropertyBlock(mpb);
                            Color emission = mpb.GetColor("_EmissionColor");
                            Assert.Greater(emission.r + emission.g + emission.b, 0.1f, $"{expectedWeapon.Value} {tier} must emit.");

                            if (k == 0 && t > 0)
                            {
                                if (t > 1)
                                    Assert.AreNotEqual(prevTierEmission, emission, $"Tier{t} emission must differ from Tier{t - 1}.");
                                prevTierEmission = emission;
                            }
                        }

                        if (shared.HasProperty("_BaseColor"))
                            Assert.AreEqual(sharedBaseBefore, shared.GetColor("_BaseColor"), "sharedMaterial must never be mutated.");
                    }
                }
            }
        }

        [Test]
        public void Presenter_AttachesFlashlightSpotAndVolumetricCone_AndTogglesCleanly()
        {
            CoopRemotePlayerPresenter presenter = CreatePresenter(slot: 4);
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;

            Light spot = presenter.FlashlightSpotLight;
            MeshFilter coneMeshFilter = presenter.FlashlightConeMeshFilter;
            MeshRenderer coneRenderer = presenter.FlashlightConeRenderer;

            Assert.IsNotNull(spot);
            Assert.AreEqual(LightType.Spot, spot.type);
            Assert.AreEqual(LightShadows.None, spot.shadows);

            Assert.IsNotNull(coneMeshFilter);
            Assert.IsNotNull(coneMeshFilter.sharedMesh);
            Assert.Greater(coneMeshFilter.sharedMesh.vertexCount, 0);

            Assert.IsNotNull(coneRenderer);
            Assert.IsNotNull(coneRenderer.sharedMaterial);
            Assert.IsNotNull(coneRenderer.sharedMaterial.shader);
            Assert.AreNotEqual("Standard", coneRenderer.sharedMaterial.shader.name, "Flashlight cone must use URP shader, never Built-in Standard.");
            Assert.AreEqual(ShadowCastingMode.Off, coneRenderer.shadowCastingMode);
            Assert.AreEqual(0, coneRenderer.gameObject.GetComponentsInChildren<Collider>(true).Length, "Volumetric cone must have zero colliders.");

            // Starts off
            Assert.IsFalse(presenter.IsFlashlightActive);
            Assert.IsFalse(spot.enabled);
            Assert.IsFalse(coneRenderer.enabled);

            // Toggle ON looking up (-30 deg pitch)
            var onUp = new PlayerSnapshotEntry(4, new Vec3(0f, 0f, 0f), 0f, -30f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            presenter.PushSnapshot(1u, in onUp);
            presenter.PushSnapshot(2u, in onUp);
            presenter.Interpolate(2u * dt + 0.100);

            Assert.IsTrue(presenter.IsFlashlightActive);
            Assert.IsTrue(spot.enabled);
            Assert.IsTrue(coneRenderer.enabled);
            Assert.Greater(presenter.FlashlightForward.y, 0.40f, "Flashlight forward must tilt upward when pitch is -30 deg.");

            // Toggle ON looking down (+25 deg pitch)
            var onDown = new PlayerSnapshotEntry(4, new Vec3(0f, 0f, 0f), 0f, 25f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            presenter.PushSnapshot(3u, in onDown);
            presenter.PushSnapshot(4u, in onDown);
            presenter.Interpolate(4u * dt + 0.100);

            Assert.IsTrue(presenter.IsFlashlightActive);
            Assert.Less(presenter.FlashlightForward.y, -0.35f, "Flashlight forward must tilt downward when pitch is +25 deg.");

            // Toggle OFF
            var offEntry = new PlayerSnapshotEntry(4, new Vec3(0f, 0f, 0f), 0f, 0f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            presenter.PushSnapshot(5u, in offEntry);
            presenter.PushSnapshot(6u, in offEntry);
            presenter.Interpolate(6u * dt + 0.100);

            Assert.IsFalse(presenter.IsFlashlightActive);
            Assert.IsFalse(spot.enabled);
            Assert.IsFalse(coneRenderer.enabled);

            // Toggle ON again
            presenter.PushSnapshot(7u, in onUp);
            presenter.PushSnapshot(8u, in onUp);
            presenter.Interpolate(8u * dt + 0.100);
            Assert.IsTrue(presenter.IsFlashlightActive);

            // Dead disables flashlight even if flag bit is set
            var deadEntry = new PlayerSnapshotEntry(4, new Vec3(0f, 0f, 0f), 0f, 0f, PlayerSnapshotStance.Airborne, 0, OverclockTier.Tier0, PlayerSnapshotFlags.Downed | PlayerSnapshotFlags.Flashlight);
            presenter.PushSnapshot(9u, in deadEntry);
            presenter.PushSnapshot(10u, in deadEntry);
            presenter.Interpolate(10u * dt + 0.100);

            Assert.IsFalse(presenter.IsFlashlightActive);
            Assert.IsFalse(spot.enabled);
            Assert.IsFalse(coneRenderer.enabled);
        }
    }
}
