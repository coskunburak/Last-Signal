using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopZombieAnimationAndBarricadePlayModeTests
    {
        private static readonly string[] InspectedBoneNames =
        {
            "B-hips",
            "B-spine",
            "B-chest",
            "B-upper_arm.L",
            "B-upper_arm.R",
            "B-forearm.L",
            "B-thigh.L",
            "B-shin.L"
        };

        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;

            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i] != null)
                    _surfaces[i].RemoveData();
            }
            _surfaces.Clear();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private void BuildTestNavFloor()
        {
            var envRoot = Track(new GameObject("AnimDiagNavFloor"));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);

            Physics.SyncTransforms();

            var surface = envRoot.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            _surfaces.Add(surface);
        }

        [UnityTest]
        public IEnumerator WP01_RealShamblerPrefab_AllAnimatorStates_DeformHumanoidBones_WithoutManualAnimatorUpdate()
        {
#if !UNITY_EDITOR
            Assert.Ignore("Prefab path inspection requires UNITY_EDITOR.");
            yield break;
#else
            BuildTestNavFloor();

            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            CoopPolygonThemeCatalog catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(prefab, Is.Not.Null, "PF_Zombie_Shambler.prefab must exist.");
            Assert.That(catalog, Is.Not.Null, "CoopPolygonThemeCatalog.asset must exist.");

            var matchGo = Track(new GameObject("AnimDiag_Match"));
            var match = matchGo.AddComponent<CoopZombieMatchController>();
            var playerGo = Track(new GameObject("AnimDiag_Player"));
            playerGo.transform.position = new Vector3(0f, 0f, -6f);
            match.ConfigureSceneReferences(catalog, Array.Empty<Light>(), null, null);
            yield return null;

            GameObject zombieGo = Track(UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity));
            var agent = zombieGo.GetComponent<CoopZombieAgent>();
            var adapter = zombieGo.GetComponent<ZombieRuntimeAdapter>();
            var animator = zombieGo.GetComponentInChildren<Animator>(true);

            Assert.That(agent, Is.Not.Null);
            Assert.That(adapter, Is.Not.Null);
            Assert.That(animator, Is.Not.Null);

            Transform[] bones = CollectInspectedBones(zombieGo.transform);
            Quaternion[] bindRots = CaptureBoneLocalRotations(bones);

            ZombieArchetypeSpec spec = match.Catalog.Zombies[ZombieArchetype.Shambler];
            agent.Initialize(501, ZombieArchetype.Shambler, 120f, spec, match, null, playerGo.transform, catalog);
            match.enabled = false;
            match.SpawnDirector?.UnregisterAgent(agent);
            yield return null;

            Debug.Log(
                $"[AnimDiag][Init] enabled={animator.enabled} isInitialized={animator.isInitialized} isHuman={animator.isHuman} " +
                $"hasAvatar={animator.avatar != null} avatarValid={(animator.avatar != null && animator.avatar.isValid)} " +
                $"avatarHuman={(animator.avatar != null && animator.avatar.isHuman)} " +
                $"controller={(animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "NULL")} " +
                $"culling={animator.cullingMode} speed={animator.speed:F2} layers={animator.layerCount} " +
                $"w0={(animator.layerCount > 0 ? animator.GetLayerWeight(0) : -1f):F2} " +
                $"w1={(animator.layerCount > 1 ? animator.GetLayerWeight(1) : -1f):F2}");

            Assert.That(animator.enabled, Is.True);
            Assert.That(animator.isInitialized, Is.True, "Animator must be initialized.");
            Assert.That(animator.isHuman, Is.True, "Animator must resolve as Humanoid.");
            Assert.That(animator.avatar != null && animator.avatar.isValid, Is.True, "Avatar must be valid.");

            var checks = new (string label, CoopZombieLocomotionPhase phase, float speed, bool crawler, float minMotionDeg)[]
            {
                ("Idle", CoopZombieLocomotionPhase.Idle, 0f, false, 0.3f),
                ("Locomotion", CoopZombieLocomotionPhase.ApproachWindow, 1.8f, false, 4.0f),
                ("Run", CoopZombieLocomotionPhase.ChaseTarget, 4.5f, false, 4.0f),
                ("Turn", CoopZombieLocomotionPhase.Turn, 0f, false, 4.0f),
                ("TearBarricade", CoopZombieLocomotionPhase.TearBarricade, 0f, false, 4.0f),
                ("VaultWindow", CoopZombieLocomotionPhase.VaultWindow, 0f, false, 4.0f),
                ("AttackSwing", CoopZombieLocomotionPhase.AttackSwing, 0f, false, 4.0f),
                ("KickAttack", CoopZombieLocomotionPhase.KickAttack, 0f, false, 4.0f),
                ("Crawl", CoopZombieLocomotionPhase.ChaseTarget, 0.85f, true, 4.0f)
            };

            for (int c = 0; c < checks.Length; c++)
            {
                var chk = checks[c];
                adapter.SetLocomotionState(chk.phase, chk.speed, chk.crawler);

                // Let real Unity PlayMode frame loop advance past crossfade (no manual animator.Update!)
                yield return new WaitForSeconds(0.18f);

                Quaternion[] sampleA = CaptureBoneLocalRotations(bones);
                AnimatorStateInfo infoStart = animator.GetCurrentAnimatorStateInfo(0);

                yield return new WaitForSeconds(0.32f);

                Quaternion[] sampleB = CaptureBoneLocalRotations(bones);
                AnimatorStateInfo infoEnd = animator.GetCurrentAnimatorStateInfo(0);
                AnimatorClipInfo[] clipInfos = animator.GetCurrentAnimatorClipInfo(0);
                string clipName = clipInfos.Length > 0 && clipInfos[0].clip != null ? clipInfos[0].clip.name : "NONE";

                float maxMotion = MaxBoneDeltaDegrees(sampleA, sampleB);
                float maxBindDelta = MaxBoneDeltaDegrees(bindRots, sampleB);

                Debug.Log(
                    $"[AnimDiag][State={chk.label}] clips={clipInfos.Length} clip={clipName} " +
                    $"hashStart={infoStart.shortNameHash} hashEnd={infoEnd.shortNameHash} " +
                    $"normT={infoStart.normalizedTime:F3}->{infoEnd.normalizedTime:F3} " +
                    $"motionDeg={maxMotion:F2} bindDeg={maxBindDelta:F2} speed={animator.speed:F2}");

                Assert.That(clipInfos.Length, Is.GreaterThan(0), $"State {chk.label} must have >= 1 active clip.");
                Assert.That(infoEnd.normalizedTime, Is.GreaterThan(infoStart.normalizedTime + 0.01f),
                    $"State {chk.label} normalizedTime must advance cleanly in real PlayMode.");
                if (chk.label == "Idle")
                    Assert.That(maxMotion > 0.3f || maxBindDelta > 5.0f, Is.True, "Idle must animate or leave bind pose.");
                else
                    Assert.That(maxMotion, Is.GreaterThan(chk.minMotionDeg), $"State {chk.label} bones did not deform ({maxMotion:F2} deg).");
            }
#endif
        }

        [UnityTest]
        public IEnumerator WP02_RealArenaScene_ZombieBreachesBarricadeAndAnimates_WhenPlayerLooksAway()
        {
#if !UNITY_EDITOR
            Assert.Ignore("Arena scene PlayMode loading uses EditorSceneManager in UNITY_EDITOR.");
            yield break;
#else
            var loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone)
                yield return null;

            yield return null;

            Scene activeScene = SceneManager.GetActiveScene();
            int missingScriptCount = CountMissingScriptBehaviours(activeScene);
            Assert.That(missingScriptCount, Is.EqualTo(0),
                $"CZ_Arena_AshCreek.unity must have 0 missing script behaviours, found {missingScriptCount}.");

            CoopZombieMatchController match = UnityEngine.Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopPlayerController player = UnityEngine.Object.FindAnyObjectByType<CoopPlayerController>();
            CoopBarricadeWindow[] windows = UnityEngine.Object.FindObjectsByType<CoopBarricadeWindow>();
            CoopZombieSpawnPoint[] spawns = UnityEngine.Object.FindObjectsByType<CoopZombieSpawnPoint>();

            Assert.That(match, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopZombieMatchController.");
            Assert.That(player, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopPlayerController.");
            Assert.That(windows.Length, Is.EqualTo(8), "CZ_Arena_AshCreek must load all 8 CoopBarricadeWindow components.");
            Assert.That(spawns.Length, Is.EqualTo(8), "CZ_Arena_AshCreek must load all 8 CoopZombieSpawnPoint components.");

            CoopWaveSpawnDirector director = match.SpawnDirector;
            Assert.That(director, Is.Not.Null);

            Debug.Log(
                $"[AnimDiag][Arena] themeCatalog={(match.ThemeCatalog != null)} windows={windows.Length} spawns={spawns.Length} " +
                $"missingScripts={missingScriptCount} phase={match.Phase} wave={match.CurrentWave}");

            Time.timeScale = 2.5f;

            // Wait for real Unity Update() intermission -> Wave 1 spawn
            float simWaited = 0f;
            while (director.ActiveAgents.Count == 0 && simWaited < 10.0f)
            {
                yield return null;
                simWaited += Time.deltaTime;
            }

            Assert.That(director.ActiveAgents.Count, Is.GreaterThan(0),
                $"Wave 1 must spawn at least one zombie in CZ_Arena_AshCreek (waited {simWaited:F1}s, phase={match.Phase}).");

            CoopZombieAgent zombie = director.ActiveAgents[0];
            Assert.That(zombie, Is.Not.Null);
            Animator animator = zombie.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "Spawned arena zombie must use PF_Zombie_* prefab Animator.");
            Assert.That(animator.isHuman, Is.True);
            Assert.That(animator.isInitialized, Is.True);

            // Turn player completely AWAY from zombie to verify zombies breach barricades even when unseen
            Vector3 awayDir = player.transform.position - zombie.transform.position;
            awayDir.y = 0f;
            if (awayDir.sqrMagnitude > 0.01f)
                player.transform.rotation = Quaternion.LookRotation(awayDir.normalized, Vector3.up);

            Transform[] bones = CollectInspectedBones(zombie.transform);
            bool sawApproach = false;
            bool sawTear = false;
            bool sawVault = false;
            bool sawInterior = false;
            string approachClip = string.Empty;
            string tearClip = string.Empty;
            string vaultClip = string.Empty;
            string interiorClip = string.Empty;
            int minPlanksObserved = BalanceCatalog.MaxBarricadePlanks;
            float maxBoneMotionDeg = 0f;

            // Step real Unity frame loop (MatchController.Update -> NavMeshAgent -> Animator, zero manual animator.Update!)
            Quaternion[] prevSample = CaptureBoneLocalRotations(bones);
            float sampleElapsed = 0f;
            float chaseElapsed = 0f;
            float simElapsed = 0f;
            while (simElapsed < 28.0f)
            {
                yield return null;
                simElapsed += Time.deltaTime;
                sampleElapsed += Time.deltaTime;

                if (zombie == null || zombie.IsDead)
                    break;

                if (sampleElapsed >= 0.12f)
                {
                    Quaternion[] currSample = CaptureBoneLocalRotations(bones);
                    float deltaDeg = MaxBoneDeltaDegrees(prevSample, currSample);
                    if (deltaDeg > maxBoneMotionDeg)
                        maxBoneMotionDeg = deltaDeg;
                    prevSample = currSample;
                    sampleElapsed = 0f;
                }

                if (zombie.LocomotionPhase == CoopZombieLocomotionPhase.ApproachWindow)
                {
                    sawApproach = true;
                    RecordSettledClipName(animator, ref approachClip);
                }
                else if (zombie.LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade)
                {
                    sawTear = true;
                    RecordSettledClipName(animator, ref tearClip);
                }
                else if (zombie.LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow)
                {
                    sawVault = true;
                    RecordSettledClipName(animator, ref vaultClip);
                }
                else if (zombie.LocomotionPhase == CoopZombieLocomotionPhase.ChaseTarget)
                {
                    sawInterior = true;
                    chaseElapsed += Time.deltaTime;
                    if (chaseElapsed >= 0.20f)
                        RecordSettledClipName(animator, ref interiorClip);
                }

                for (int w = 0; w < windows.Length; w++)
                {
                    int p = match.GetBarricadePlanks(windows[w].SocketId);
                    if (p < minPlanksObserved)
                        minPlanksObserved = p;
                }

                if (sawInterior && sawTear && sawVault && chaseElapsed >= 0.25f && !string.IsNullOrEmpty(interiorClip))
                    break;
            }

            Time.timeScale = 1f;

            Debug.Log(
                $"[AnimDiag][ArenaBreach] elapsedSim={simElapsed:F1}s sawApproach={sawApproach} sawTear={sawTear} " +
                $"sawVault={sawVault} sawInterior={sawInterior} minPlanks={minPlanksObserved} " +
                $"cycles={zombie.BarricadeTearCycleCount} maxMotionDeg={maxBoneMotionDeg:F2} " +
                $"approachClip={approachClip} tearClip={tearClip} vaultClip={vaultClip} interiorClip={interiorClip}");

            Assert.That(maxBoneMotionDeg, Is.GreaterThan(4.0f),
                "Arena zombie must visibly deform bones in real PlayMode frame loop.");
            Assert.That(sawTear, Is.True, "Unseen zombie must enter TearBarricade outside window.");
            Assert.That(
                tearClip == "Mixamo_Zombie_Attack" || tearClip == "Mixamo_Zombie_Kick",
                Is.True,
                $"Arena TearBarricade must play Mixamo attack/kick clip, got '{tearClip}'.");
            Assert.That(minPlanksObserved, Is.EqualTo(0),
                "Unseen zombie must tear all 6 planks off the barricade window.");
            Assert.That(sawVault, Is.True, "Unseen zombie must vault through window after tearing planks.");
            Assert.That(vaultClip, Is.EqualTo("Mixamo_Zombie_Run"),
                $"Arena VaultWindow must play Mixamo_Zombie_Run clip, got '{vaultClip}'.");
            Assert.That(sawInterior, Is.True, "Unseen zombie must finish vault and chase player inside.");
#endif
        }

        private static void RecordSettledClipName(Animator animator, ref string recorded)
        {
            if (animator == null || animator.IsInTransition(0))
                return;

            AnimatorClipInfo[] clipInfos = animator.GetCurrentAnimatorClipInfo(0);
            if (clipInfos.Length > 0 && clipInfos[0].clip != null)
                recorded = clipInfos[0].clip.name;
        }

        private static int CountMissingScriptBehaviours(Scene scene)
        {
            int missing = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            var stack = new Stack<Transform>(128);
            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] != null)
                    stack.Push(roots[r].transform);
            }

            while (stack.Count > 0)
            {
                Transform tr = stack.Pop();
                Component[] comps = tr.GetComponents<Component>();
                for (int c = 0; c < comps.Length; c++)
                {
                    if (comps[c] == null)
                        missing++;
                }

                for (int i = 0; i < tr.childCount; i++)
                    stack.Push(tr.GetChild(i));
            }

            return missing;
        }

        private static Transform[] CollectInspectedBones(Transform root)
        {
            var result = new Transform[InspectedBoneNames.Length];
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < InspectedBoneNames.Length; i++)
            {
                for (int t = 0; t < all.Length; t++)
                {
                    if (all[t].name == InspectedBoneNames[i])
                    {
                        result[i] = all[t];
                        break;
                    }
                }
            }
            return result;
        }

        private static Quaternion[] CaptureBoneLocalRotations(Transform[] bones)
        {
            var rots = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                rots[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
            return rots;
        }

        private static float MaxBoneDeltaDegrees(Quaternion[] a, Quaternion[] b)
        {
            float max = 0f;
            int len = Mathf.Min(a.Length, b.Length);
            for (int i = 0; i < len; i++)
            {
                float deg = Quaternion.Angle(a[i], b[i]);
                if (deg > max)
                    max = deg;
            }
            return max;
        }
    }
}
