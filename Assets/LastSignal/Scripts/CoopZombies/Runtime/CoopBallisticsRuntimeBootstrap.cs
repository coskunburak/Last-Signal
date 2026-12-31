using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Race-free deterministic startup bootstrapper for the entire S058 physics ballistics,
    /// DBuffer caliber decals, real-Rigidbody physical chunks, localized cell-fracturing,
    /// prop impulse, and micro-destruction stack.
    /// </summary>
    [DefaultExecutionOrder(-120)]
    [DisallowMultipleComponent]
    public sealed class CoopBallisticsRuntimeBootstrap : MonoBehaviour
    {
        public static CoopBallisticsRuntimeBootstrap Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            EnsureBootstrapped(gameObject);
        }

        private void Start()
        {
            BindSceneActorsAndNetwork();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public static CoopBallisticsRuntimeBootstrap EnsureBootstrapped(GameObject host = null)
        {
            if (Instance == null)
            {
                Instance = FindAnyObjectByType<CoopBallisticsRuntimeBootstrap>();
                if (Instance == null)
                {
                    GameObject target = host;
                    if (target == null)
                    {
                        CoopZombieMatchController match = FindAnyObjectByType<CoopZombieMatchController>();
                        if (match != null)
                            target = match.gameObject;
                    }

                    if (target == null)
                        target = new GameObject("CoopBallisticsRuntimeBootstrap");

                    Instance = target.GetComponent<CoopBallisticsRuntimeBootstrap>()
                            ?? target.AddComponent<CoopBallisticsRuntimeBootstrap>();
                }
            }

            Instance.InitializeAllSubsystems();
            Instance.BindSceneActorsAndNetwork();
            return Instance;
        }

        private void InitializeAllSubsystems()
        {
            Physics.IgnoreLayerCollision(CoopPhysicalChunkPool.ChunkPhysicsLayer, 8, true);
            Physics.IgnoreLayerCollision(CoopPhysicalChunkPool.ChunkPhysicsLayer, 9, true);

            // 1. Projectile pool FIRST so listener registration is 100% deterministic.
            CoopBallisticProjectilePool projectilePool = GetOrEnsureComponent<CoopBallisticProjectilePool>(
                CoopBallisticProjectilePool.Instance);
            projectilePool.EnsurePrewarmed();

            // 2. Pre-warm all pooled subsystems before registering them.
            CoopBulletImpactDecalPool decalPool = GetOrEnsureComponent<CoopBulletImpactDecalPool>(
                CoopBulletImpactDecalPool.Instance);
            decalPool.EnsurePrewarmed();

            CoopPhysicalChunkPool chunkPool = GetOrEnsureComponent<CoopPhysicalChunkPool>(
                CoopPhysicalChunkPool.Instance);
            chunkPool.EnsurePrewarmed();

            CoopImpactDebrisPool debrisPool = GetOrEnsureComponent<CoopImpactDebrisPool>(
                CoopImpactDebrisPool.Instance);
            debrisPool.EnsurePrewarmed();

            CoopBallisticImpulseDispatcher impulseDispatcher = GetOrEnsureComponent<CoopBallisticImpulseDispatcher>(
                CoopBallisticImpulseDispatcher.Instance);

            CoopDestructiblePropRegistry destructibleRegistry = GetOrEnsureComponent<CoopDestructiblePropRegistry>(
                CoopDestructiblePropRegistry.Instance);

            CoopFracturablePropRegistry fracturableRegistry = GetOrEnsureComponent<CoopFracturablePropRegistry>(
                CoopFracturablePropRegistry.Instance);
            fracturableRegistry.ScanAndRegisterSceneProps();

            // 3. Explicit race-free listener registration (zero dependence on OnEnable order).
            projectilePool.RegisterImpactListener(decalPool);
            projectilePool.RegisterImpactListener(chunkPool);
            projectilePool.RegisterImpactListener(debrisPool);
            projectilePool.RegisterImpactListener(impulseDispatcher);
            projectilePool.RegisterImpactListener(destructibleRegistry);
            projectilePool.RegisterImpactListener(fracturableRegistry);

            // 4. Apply active lighting quality preset if present.
            CoopLightingController lighting = FindAnyObjectByType<CoopLightingController>();
            if (lighting != null)
            {
                LightingQualityPreset preset = lighting.CurrentQualityPreset;
                decalPool.ApplyQualityPreset(preset);
                debrisPool.ApplyQualityPreset(preset);
            }
        }

        private void BindSceneActorsAndNetwork()
        {
            CoopBallisticProjectilePool projectilePool = CoopBallisticProjectilePool.Instance;
            if (projectilePool == null)
                return;

            CoopVfxPoolManager vfxPool = CoopVfxPoolManager.Instance ?? FindAnyObjectByType<CoopVfxPoolManager>();
            if (vfxPool != null)
                projectilePool.RegisterImpactListener(vfxPool);

            CoopWeaponAudioPresenter audioPresenter = FindAnyObjectByType<CoopWeaponAudioPresenter>();
            if (audioPresenter != null)
                projectilePool.RegisterImpactListener(audioPresenter);

            CoopPlayerController player = FindAnyObjectByType<CoopPlayerController>();
            if (player != null && player.TryGetComponent<CharacterController>(out CharacterController playerCc))
            {
                CoopPhysicalChunkPool.Instance?.IgnoreActorCollider(playerCc);
                CoopFracturablePropRegistry.Instance?.IgnoreActorCollider(playerCc);
            }

            CoopWeaponNetworkBridge bridge = GetComponent<CoopWeaponNetworkBridge>()
                                          ?? FindAnyObjectByType<CoopWeaponNetworkBridge>();
            if (bridge != null)
            {
                CoopZombieMatchController match = GetComponent<CoopZombieMatchController>()
                                               ?? FindAnyObjectByType<CoopZombieMatchController>();
                BalanceCatalog catalog = match != null ? match.Catalog : null;
                byte localSlot = match != null ? (byte)Mathf.Clamp(match.LocalPlayerId.Slot, 0, 255) : (byte)0;
                projectilePool.BindNetworkBridge(bridge, catalog, localSlot);
            }
        }

        private T GetOrEnsureComponent<T>(T existingSingleton) where T : Component
        {
            if (existingSingleton != null)
                return existingSingleton;

            T onHost = GetComponent<T>();
            if (onHost != null)
                return onHost;

            T inScene = FindAnyObjectByType<T>();
            if (inScene != null)
                return inScene;

            return gameObject.AddComponent<T>();
        }
    }
}
