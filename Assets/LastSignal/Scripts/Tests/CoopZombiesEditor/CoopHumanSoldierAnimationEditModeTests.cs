using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopHumanSoldierAnimationEditModeTests
    {
        private static void EnsureSuiteBuilt()
        {
            if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CoopHumanSoldierAnimationAuthoringMenu.ControllerAssetPath) == null ||
                AssetDatabase.LoadAssetAtPath<GameObject>(CoopHumanSoldierAnimationAuthoringMenu.MalePrefabPath) == null)
            {
                CoopHumanSoldierAnimationAuthoringMenu.BuildHumanSoldierAnimationSuite();
            }
        }

        [Test]
        public void HumanSoldierSuiteAssets_ExistAndBindCleanlyOnThemeCatalog()
        {
            EnsureSuiteBuilt();

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                CoopHumanSoldierAnimationAuthoringMenu.ControllerAssetPath);
            var femaleOverride = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(
                CoopHumanSoldierAnimationAuthoringMenu.FemaleOverrideAssetPath);
            var malePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                CoopHumanSoldierAnimationAuthoringMenu.MalePrefabPath);
            var femalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                CoopHumanSoldierAnimationAuthoringMenu.FemalePrefabPath);
            var catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                CoopHumanSoldierAnimationAuthoringMenu.ThemeCatalogPath);

            Assert.IsNotNull(controller, "AC_CoopPlayer_Soldier.controller must exist.");
            Assert.IsNotNull(femaleOverride, "AC_CoopPlayer_Soldier_Female.overrideController must exist.");
            Assert.IsNotNull(malePrefab, "PF_Player_SoldierBody_M.prefab must exist.");
            Assert.IsNotNull(femalePrefab, "PF_Player_SoldierBody_F.prefab must exist.");
            Assert.IsNotNull(catalog, "CoopPolygonThemeCatalog.asset must exist.");

            Assert.AreEqual(3, controller.layers.Length, "Controller must declare Base, UpperBody_Combat, and Hands_Grip layers.");
            Assert.AreEqual("UpperBody_Combat", controller.layers[1].name);
            Assert.IsNotNull(controller.layers[1].avatarMask);
            Assert.AreEqual("Hands_Grip", controller.layers[2].name);
            Assert.IsNotNull(controller.layers[2].avatarMask);

            AnimationClip[] clips = controller.animationClips;
            Assert.GreaterOrEqual(clips.Length, 40, "Soldier controller must bind >= 40 Human Soldier clips.");
            for (int i = 0; i < clips.Length; i++)
                Assert.IsNotNull(clips[i], $"AnimationClip at index {i} must not be null.");

            Assert.AreSame(controller, catalog.PlayerSoldierAnimatorController);
            Assert.AreSame(femaleOverride, catalog.PlayerSoldierFemaleOverrideController);
            Assert.AreSame(malePrefab, catalog.PlayerSoldierBodyMalePrefab);
            Assert.AreSame(femalePrefab, catalog.PlayerSoldierBodyFemalePrefab);
            Assert.AreSame(malePrefab, catalog.GetPlayerSoldierBodyPrefab(useFemaleVariant: false));
            Assert.AreSame(femalePrefab, catalog.GetPlayerSoldierBodyPrefab(useFemaleVariant: true));
        }

        [Test]
        public void LegacyHumanAnimationPacks_AreRemoved_WhileZombieAnimationPacksRemainIntact()
        {
            Assert.IsFalse(Directory.Exists("Assets/ThirdParty/Animation/AnimationLibraries/Universal Animation Library[Standard] 2"));
            Assert.IsFalse(Directory.Exists("Assets/ThirdParty/Animation/AnimationLibraries/Universal Animation Library 2[Standard] 2"));
            Assert.IsFalse(Directory.Exists("Assets/ThirdParty/Animation/CrouchAndSlide"));
            Assert.IsFalse(Directory.Exists("Assets/LastSignal/Animations/Weapons/Grip"));
            Assert.IsFalse(File.Exists("Assets/LastSignal/Animations/Zombie/Controllers/AC_Zombie_Shambler.controller"));

            Assert.IsTrue(Directory.Exists("Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male"));
            Assert.IsTrue(Directory.Exists("Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Female"));

            // Zombie animation packs & controller must remain untouched
            Assert.IsTrue(Directory.Exists("Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations"));
            Assert.IsTrue(Directory.Exists("Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation"));
            Assert.IsTrue(File.Exists("Assets/LastSignal/Animations/CoopZombies/AC_CoopZombie.controller"));
        }

        [Test]
        public void SoldierBodyPrefabs_UseUrpLitMaterials_ZeroBuiltInOrPinkShaders()
        {
            EnsureSuiteBuilt();

            GameObject[] prefabs =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>(CoopHumanSoldierAnimationAuthoringMenu.MalePrefabPath),
                AssetDatabase.LoadAssetAtPath<GameObject>(CoopHumanSoldierAnimationAuthoringMenu.FemalePrefabPath)
            };

            for (int p = 0; p < prefabs.Length; p++)
            {
                GameObject prefab = prefabs[p];
                Assert.IsNotNull(prefab);
                var animator = prefab.GetComponentInChildren<Animator>(true);
                var driver = prefab.GetComponent<CoopPlayerAnimatorDriver>();
                Assert.IsNotNull(animator);
                Assert.IsNotNull(driver);
                Assert.IsFalse(animator.applyRootMotion, "Root motion must stay disabled for CSP/NGO authority.");

                SkinnedMeshRenderer[] renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.Greater(renderers.Length, 0);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] mats = renderers[r].sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Assert.IsNotNull(mats[m]);
                        Assert.AreEqual("Universal Render Pipeline/Lit", mats[m].shader.name,
                            $"Material {mats[m].name} must use Universal Render Pipeline/Lit.");
                    }
                }
            }
        }

        [Test]
        public void CoopPlayerAnimatorDriver_AppliesAllStatesAndTriggersWithZeroExceptions()
        {
            EnsureSuiteBuilt();
            GameObject malePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoopHumanSoldierAnimationAuthoringMenu.MalePrefabPath);
            GameObject instance = Object.Instantiate(malePrefab);
            try
            {
                var driver = instance.GetComponent<CoopPlayerAnimatorDriver>();
                Assert.IsNotNull(driver);

                CoopPlayerAnimationState state = CoopPlayerAnimationMapper.BuildState(
                    new Vec3(1.2f, 0f, 4.5f),
                    yawDeg: 35f,
                    pitchDeg: -15f,
                    new WeaponId("wpn_ar556_carbine"),
                    isAiming: true,
                    isSprinting: false,
                    isReloading: false,
                    isGrounded: true,
                    isDowned: false,
                    isDead: false,
                    isBleeding: true);

                driver.ApplyState(in state, 0.016f);
                driver.TriggerFire(isAiming: true);
                driver.TriggerReload();
                driver.TriggerQuickMelee();
                driver.TriggerThrowGrenade();
                driver.TriggerWeaponSwap();
                driver.TriggerHitReact(2);
                driver.TriggerJump();
                driver.SetBodyVisibilityMode(visible: false, castShadowsOnly: true);

                Assert.AreEqual(CoopSoldierWeaponClass.AssaultRifle, driver.LastAppliedState.WeaponClass);
                Assert.AreEqual(CoopSoldierPosture.Standing, driver.LastAppliedState.Posture);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
