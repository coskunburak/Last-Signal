using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class CoopZombieDeathCleanlinessPlayModeTests
    {
        private readonly List<Object> _spawned = new List<Object>();
        private bool _savedReducedGore;

        [SetUp]
        public void SetUp()
        {
            _savedReducedGore = CoopGoreSettings.ReducedGoreEnabled;
            CoopGoreSettings.SetReducedGore(false, persist: false);
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            CoopBallisticGibPool.Instance?.ClearAll();
            CoopGoreVfxPool.Instance?.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            CoopBallisticGibPool.Instance?.ClearAll();
            CoopGoreVfxPool.Instance?.ClearAll();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            DestroySingletonIfPresent(CoopZombieDeathCorpsePool.Instance);
            DestroySingletonIfPresent(CoopSeveredLimbPool.Instance);
            DestroySingletonIfPresent(CoopBallisticGibPool.Instance);
            DestroySingletonIfPresent(CoopJaggedStumpPool.Instance);
            DestroySingletonIfPresent(CoopArterialSprayPool.Instance);
            DestroySingletonIfPresent(CoopExpandingBloodDecalPool.Instance);
            DestroySingletonIfPresent(CoopGoreCrunchAudioController.Instance);
            DestroySingletonIfPresent(CoopExplosiveGoreOrchestrator.Instance);
            DestroySingletonIfPresent(CoopBo6KillAudioController.Instance);
            DestroySingletonIfPresent(CoopGoreVfxPool.Instance);

            CoopGoreSettings.SetReducedGore(_savedReducedGore, persist: false);
        }

        private static void DestroySingletonIfPresent(MonoBehaviour mb)
        {
            if (mb != null)
                Object.DestroyImmediate(mb.gameObject);
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator AllSixZombiePrefabs_BoneMountAllVisualSignifiers_NoRootVisualPrimitives()
        {
            yield return null;

            ZombieArchetype[] archetypes =
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker,
                ZombieArchetype.SignalHusk
            };

            for (int i = 0; i < archetypes.Length; i++)
            {
                ZombieArchetype archetype = archetypes[i];
                string path = $"Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_{archetype}.prefab";
                GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Missing prefab at {path}");

                Transform leftEye = FindChildRecursive(prefab.transform, "LeftEyeGlow");
                Transform rightEye = FindChildRecursive(prefab.transform, "RightEyeGlow");
                Assert.IsNotNull(leftEye, $"{prefab.name} missing LeftEyeGlow");
                Assert.IsNotNull(rightEye, $"{prefab.name} missing RightEyeGlow");
                Assert.AreEqual("B-head", leftEye.parent.name, $"{prefab.name} LeftEyeGlow must be bone-mounted on B-head.");
                Assert.AreEqual("B-head", rightEye.parent.name, $"{prefab.name} RightEyeGlow must be bone-mounted on B-head.");

                if (archetype == ZombieArchetype.ArmoredRiot)
                {
                    Transform helmet = FindChildRecursive(prefab.transform, "RiotHelmetProxy");
                    Transform vest = FindChildRecursive(prefab.transform, "RiotVestProxy");
                    Assert.IsNotNull(helmet);
                    Assert.IsNotNull(vest);
                    Assert.AreEqual("B-head", helmet.parent.name, "RiotHelmetProxy must be bone-mounted on B-head.");
                    Assert.AreEqual("B-chest", vest.parent.name, "RiotVestProxy must be bone-mounted on B-chest.");
                }
                else if (archetype == ZombieArchetype.Howler)
                {
                    Transform throat = FindChildRecursive(prefab.transform, "HowlerThroatGlow");
                    Assert.IsNotNull(throat);
                    Assert.That(throat.parent.name == "B-neck" || throat.parent.name == "B-chest", Is.True,
                        "HowlerThroatGlow must be bone-mounted on B-neck or B-chest.");
                }
                else if (archetype == ZombieArchetype.SignalHusk)
                {
                    Transform noduleGlow = FindChildRecursive(prefab.transform, "BossNoduleGlow");
                    Transform noduleHitbox = prefab.transform.Find("Hitbox_BossNodule");
                    Assert.IsNotNull(noduleGlow);
                    Assert.IsNotNull(noduleHitbox);
                    Assert.AreEqual("B-chest", noduleGlow.parent.name, "BossNoduleGlow must be bone-mounted on B-chest.");
                    Assert.AreEqual(0, noduleHitbox.GetComponentsInChildren<Renderer>(true).Length,
                        "Hitbox_BossNodule must contain only the hitbox collider, not floating visual renderers.");
                }
                else if (archetype == ZombieArchetype.Stalker)
                {
                    Transform sL = FindChildRecursive(prefab.transform, "StalkerEyeGlow_L");
                    Transform sR = FindChildRecursive(prefab.transform, "StalkerEyeGlow_R");
                    Assert.IsNotNull(sL);
                    Assert.IsNotNull(sR);
                    Assert.AreEqual("B-head", sL.parent.name, "StalkerEyeGlow_L must be bone-mounted on B-head.");
                    Assert.AreEqual("B-head", sR.parent.name, "StalkerEyeGlow_R must be bone-mounted on B-head.");
                    Assert.IsFalse(sL.GetComponent<Renderer>().enabled, "StalkerEyeGlow_L must start disabled.");
                    Assert.IsFalse(sR.GetComponent<Renderer>().enabled, "StalkerEyeGlow_R must start disabled.");
                }
            }
        }

        [UnityTest]
        public IEnumerator BigAndSpecialZombies_OnDeath_ExtinguishGlowsClearHitFlashAndLeaveZeroFloatingRootMeshes()
        {
            CoopPolygonThemeCatalog catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");

            ZombieArchetype[] specials =
            {
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Howler,
                ZombieArchetype.SignalHusk,
                ZombieArchetype.Stalker
            };

            var mpb = new MaterialPropertyBlock();
            int baseColorId = Shader.PropertyToID("_BaseColor");
            var hitFlashColor = new Color(0.95f, 0.32f, 0.28f, 1f);

            for (int i = 0; i < specials.Length; i++)
            {
                ZombieArchetype archetype = specials[i];
                GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_{archetype}.prefab");
                Assert.IsNotNull(prefab);

                GameObject go = Track(Object.Instantiate(prefab, new Vector3(i * 4f, 0f, 0f), Quaternion.identity));
                CoopZombieAgent agent = go.GetComponent<CoopZombieAgent>();
                agent.SetHostAuthority(true);
                agent.Initialize(
                    entityId: 900 + i,
                    archetype: archetype,
                    maxHp: 300f,
                    spec: null,
                    match: null,
                    barricade: null,
                    targetPlayer: null,
                    catalog: catalog);

                yield return null;

                bool killed = agent.ApplyDamage(
                    50000,
                    HitZoneKind.Torso,
                    isHeadshot: false,
                    AmmoModType.None,
                    attacker: null,
                    go.transform.position + Vector3.up * 1.0f,
                    Vector3.forward,
                    out _);

                Assert.IsTrue(killed, $"{archetype} must die from lethal damage.");
                Assert.IsTrue(agent.IsDead);

                CoopZombieEyeGlowController eyeGlow = go.GetComponent<CoopZombieEyeGlowController>();
                Assert.IsNotNull(eyeGlow);
                eyeGlow.TickFade(0.30f);
                yield return null;

                Assert.AreEqual(0, eyeGlow.LitEyeCount, $"{archetype} must have 0 lit eyes after death.");
                AssertRendererDisabled(FindChildRecursive(go.transform, "LeftEyeGlow"), archetype + " LeftEyeGlow");
                AssertRendererDisabled(FindChildRecursive(go.transform, "RightEyeGlow"), archetype + " RightEyeGlow");
                AssertRendererDisabled(FindChildRecursive(go.transform, "HowlerThroatGlow"), archetype + " HowlerThroatGlow");
                AssertRendererDisabled(FindChildRecursive(go.transform, "BossNoduleGlow"), archetype + " BossNoduleGlow");
                AssertRendererDisabled(FindChildRecursive(go.transform, "StalkerEyeGlow_L"), archetype + " StalkerEyeGlow_L");
                AssertRendererDisabled(FindChildRecursive(go.transform, "StalkerEyeGlow_R"), archetype + " StalkerEyeGlow_R");

                // Verify hit-flash was cleared on body/armor renderers
                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
                for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
                {
                    Renderer r = renderers[rIdx];
                    if (r == null || r is ParticleSystemRenderer)
                        continue;
                    r.GetPropertyBlock(mpb);
                    Color c = mpb.GetColor(baseColorId);
                    float diff = Mathf.Abs(c.r - hitFlashColor.r) + Mathf.Abs(c.g - hitFlashColor.g) + Mathf.Abs(c.b - hitFlashColor.b);
                    Assert.Greater(diff, 0.05f, $"{archetype} renderer {r.name} must not remain stuck in hit-flash red after death.");
                }

                // Verify ResetForPool restores cleanly without re-enabling StalkerEyeGlow_L/R
                agent.ResetForPool();
                if (archetype == ZombieArchetype.Stalker)
                {
                    AssertRendererDisabled(FindChildRecursive(go.transform, "StalkerEyeGlow_L"), "StalkerEyeGlow_L after ResetForPool");
                    AssertRendererDisabled(FindChildRecursive(go.transform, "StalkerEyeGlow_R"), "StalkerEyeGlow_R after ResetForPool");
                }
            }
        }

        [UnityTest]
        public IEnumerator ZombieHeadPop_SpawnsSingleStumpPerJoint_AndNoDuplicateVisceralGibBurst()
        {
            CoopPolygonThemeCatalog catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            Assert.IsNotNull(prefab);

            if (CoopGoreVfxPool.Instance != null)
                Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);

            GameObject go = Track(Object.Instantiate(prefab, Vector3.zero, Quaternion.identity));
            CoopZombieAgent agent = go.GetComponent<CoopZombieAgent>();
            agent.SetHostAuthority(true);
            agent.Initialize(
                entityId: 950,
                archetype: ZombieArchetype.Shambler,
                maxHp: 200f,
                spec: null,
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: catalog);

            yield return null;

            bool killed = agent.ApplyDamage(
                5000,
                HitZoneKind.Head,
                isHeadshot: true,
                AmmoModType.None,
                attacker: null,
                go.transform.position + Vector3.up * 1.62f,
                Vector3.forward,
                out DismemberHitOutcome outcome);

            yield return null;

            Assert.IsTrue(killed);
            Assert.IsTrue(outcome.HeadPopped);

            // Redundant CoopVisceralGoreController -> CoopGoreVfxPool pipeline must NOT fire
            Assert.That(CoopGoreVfxPool.Instance == null || CoopGoreVfxPool.Instance.TotalGibsLaunched == 0, Is.True,
                "Head-pop must not fire duplicate CoopGoreVfxPool gib bursts alongside CoopExplosiveGoreOrchestrator.");

            CoopOrganicDismembermentController organic = go.GetComponent<CoopOrganicDismembermentController>();
            CoopDismembermentBridge bridge = go.GetComponent<CoopDismembermentBridge>();
            Assert.IsNotNull(organic);
            Assert.IsNotNull(bridge);
            Assert.GreaterOrEqual(organic.ActiveAttachedStumpCount, 1);
            Assert.IsTrue(bridge.AreGoreStumpsVisible);

            // Bridge's duplicate GoreStump_Head must stay inactive when Organic already attached a jagged stump
            Transform bridgeHeadStump = FindChildRecursive(go.transform, "GoreStump_Head");
            if (bridgeHeadStump != null)
                Assert.IsFalse(bridgeHeadStump.gameObject.activeSelf, "Duplicate GoreStump_Head must stay suppressed when JaggedStump is attached.");
        }

        [UnityTest]
        public IEnumerator ArmorPlateAndPowerUpPickups_UseSculptedMeshes_ZeroRawUnityPrimitives()
        {
            yield return null;

            GameObject armorPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Equipment/PF_Pickup_ArmorPlate.prefab");
            Assert.IsNotNull(armorPrefab);
            AssertZeroPrimitiveMeshesAndZeroColliders(armorPrefab);

            string[] powerUpNames =
            {
                "PF_PowerUp_MaxAmmo",
                "PF_PowerUp_DoubleSignal",
                "PF_PowerUp_InstaDismember",
                "PF_PowerUp_Carpenter",
                "PF_PowerUp_PowerSurge"
            };

            for (int i = 0; i < powerUpNames.Length; i++)
            {
                GameObject puPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/LastSignal/Prefabs/CoopZombies/PowerUps/{powerUpNames[i]}.prefab");
                Assert.IsNotNull(puPrefab);
                AssertZeroPrimitiveMeshesAndZeroColliders(puPrefab);

                Transform pillar = puPrefab.transform.Find("LightPillar");
                Assert.IsNotNull(pillar);
                Assert.AreEqual(0.90f, pillar.localScale.y, 0.01f);
                Material beamMat = pillar.GetComponent<Renderer>().sharedMaterial;
                Assert.IsNotNull(beamMat);
                Assert.AreEqual(1f, beamMat.GetFloat("_Surface"), 0.01f, $"{powerUpNames[i]} LightPillar must use transparent URP/Lit surface.");
            }
        }

        private static void AssertZeroPrimitiveMeshesAndZeroColliders(GameObject prefab)
        {
            Assert.AreEqual(0, prefab.GetComponentsInChildren<Collider>(true).Length, $"{prefab.name} must have 0 colliders.");
            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            Assert.Greater(filters.Length, 0, $"{prefab.name} must have at least one MeshFilter.");
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh m = filters[i].sharedMesh;
                Assert.IsNotNull(m, $"{prefab.name} MeshFilter on {filters[i].name} has null mesh.");
                Assert.That(m.name != "Cube" && m.name != "Sphere" && m.name != "Cylinder" && m.name != "Capsule", Is.True,
                    $"{prefab.name}/{filters[i].name} must use a sculpted mesh, not Unity primitive '{m.name}'.");
            }
        }

        private static void AssertRendererDisabled(Transform tr, string label)
        {
            if (tr == null)
                return;
            Renderer r = tr.GetComponent<Renderer>();
            if (r != null)
                Assert.IsFalse(r.enabled, $"{label} renderer must be disabled.");
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null)
                return null;
            if (root.name == targetName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null)
                    return found;
            }
            return null;
        }
#endif
    }
}
