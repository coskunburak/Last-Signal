using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralGoreSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _headPopCrunch;
        private static AudioClip _limbSeverTear;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _headPopCrunch = null;
            _limbSeverTear = null;
        }

        public static AudioClip GetHeadPopCrunchClip()
        {
            if (_headPopCrunch != null)
                return _headPopCrunch;

            const float dur = 0.18f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x4EAD909u;
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float envPop = Mathf.Exp(-t * 22f);
                float envCrack = Mathf.Exp(-t * 58f) + 0.55f * Mathf.Exp(-Mathf.Abs(t - 0.022f) * 85f);
                float wetSprayEnv = Mathf.Exp(-Mathf.Max(0f, t - 0.015f) * 16f);

                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.30f);

                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 52f, t / dur) * t) * 0.65f;
                float crack = Mathf.Sin(2f * Mathf.PI * 1450f * t) * 0.25f + (n - lp) * 0.72f;
                float wet = lp * 0.58f;

                float sample = (thump * envPop) + (crack * envCrack * 0.78f) + (wet * wetSprayEnv * 0.55f);
                data[i] = Mathf.Clamp(sample * 0.90f, -1f, 1f);
            }

            _headPopCrunch = CreateClip("SFeel08_WetHeadPopCrunch", data);
            return _headPopCrunch;
        }

        public static AudioClip GetLimbSeverClip()
        {
            if (_limbSeverTear != null)
                return _limbSeverTear;

            const float dur = 0.15f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x11AB5Eu;
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.28f);

                float snap = Mathf.Sin(2f * Mathf.PI * 980f * t) * Mathf.Exp(-t * 55f) * 0.42f;
                float tear = (lp * 0.65f + (n - lp) * 0.35f) * Mathf.Exp(-t * 20f);
                data[i] = Mathf.Clamp((snap + tear) * 0.85f, -1f, 1f);
            }

            _limbSeverTear = CreateClip("SFeel08_LimbSeverTear", data);
            return _limbSeverTear;
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private static float NextNoise(ref uint seed)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return ((seed & 0xFFFFu) / 32767.5f) - 1.0f;
        }
    }

    public readonly struct CompactDismemberPayload
    {
        public readonly byte Zone;
        public readonly byte Mode;
        public readonly sbyte DirX;
        public readonly sbyte DirY;
        public readonly sbyte DirZ;

        public CompactDismemberPayload(byte zone, byte mode, sbyte dirX, sbyte dirY, sbyte dirZ)
        {
            Zone = zone;
            Mode = mode;
            DirX = dirX;
            DirY = dirY;
            DirZ = dirZ;
        }

        public static CompactDismemberPayload Pack(ZombieHitZone zone, DismembermentMode mode, Vector3 bulletDirWorld)
        {
            Vector3 d = bulletDirWorld.sqrMagnitude > 0.0001f ? bulletDirWorld.normalized : Vector3.forward;
            return new CompactDismemberPayload(
                (byte)zone,
                (byte)mode,
                (sbyte)Mathf.Clamp(Mathf.RoundToInt(d.x * 127f), -127, 127),
                (sbyte)Mathf.Clamp(Mathf.RoundToInt(d.y * 127f), -127, 127),
                (sbyte)Mathf.Clamp(Mathf.RoundToInt(d.z * 127f), -127, 127));
        }

        public Vector3 UnpackDirection()
        {
            var v = new Vector3(DirX / 127f, DirY / 127f, DirZ / 127f);
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }
    }

    /// <summary>
    /// S-FEEL-08 WP-03 / WP-05: Replaces linear Lego head-detach with pooled ragged stumps,
    /// ballistic cone skull/flesh gibs, 3-layer blood VFX + 24-slot URP decals, immediate
    /// eye-glow extinguish, wet melon-crunch SFX, local 25ms ViewModel micro-hitstop, and
    /// clean pool restoration on zombie recycle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopVisceralGoreController : MonoBehaviour
    {
        [Header("Optional SFX Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _headPopCrunchClip;
        [SerializeField] private AudioClip _limbSeverClip;

        private CoopZombieAgent _agent;
        private Animator _animator;
        private CoopZombieEyeGlowController _eyeGlowController;
        private Transform _headTransform;
        private Transform _neckSocket;
        private Renderer[] _headRenderers;
        private AudioSource _spatialSource;
        private AudioSource _localPunchSource;
        private AudioClip _resolvedHeadPopClip;
        private AudioClip _resolvedLimbSeverClip;

        private Vector3 _initialHeadScale = Vector3.one;
        private bool _initialized;
        private bool _headHidden;
        private int _neckStumpHandle = -1;
        private readonly int[] _limbStumpHandles = { -1, -1, -1, -1 };
        private uint _rngSeed = 0x8F41C3u;

        public bool IsHeadHidden => _headHidden;
        public int NeckStumpHandle => _neckStumpHandle;
        public int HeadPopCount { get; private set; }
        public int LimbSeverCount { get; private set; }
        public DismembermentPlan LastPlan { get; private set; }
        public CompactDismemberPayload LastCompactPayload { get; private set; }
        public Transform CachedHeadTransform => _headTransform;
        public Transform CachedNeckSocket => _neckSocket;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            ResetForPoolInternal(deferReparent: true);
        }

        private void OnDisable()
        {
            ResetForPoolInternal(deferReparent: true);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _agent = GetComponent<CoopZombieAgent>();
            _animator = GetComponentInChildren<Animator>(true);
            _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();

            RebindHeadAndNeck();

            AudioSource[] sources = GetComponents<AudioSource>();
            if (sources.Length > 0)
                _spatialSource = sources[0];
            if (_spatialSource == null)
                _spatialSource = gameObject.AddComponent<AudioSource>();
            _spatialSource.playOnAwake = false;
            _spatialSource.loop = false;
            _spatialSource.spatialBlend = 1.0f;
            _spatialSource.dopplerLevel = 0f;
            _spatialSource.minDistance = 2.0f;
            _spatialSource.maxDistance = 32.0f;

            if (sources.Length > 1)
                _localPunchSource = sources[1];
            if (_localPunchSource == null)
                _localPunchSource = gameObject.AddComponent<AudioSource>();
            _localPunchSource.playOnAwake = false;
            _localPunchSource.loop = false;
            _localPunchSource.spatialBlend = 0.0f;
            _localPunchSource.dopplerLevel = 0f;

            _resolvedHeadPopClip = _headPopCrunchClip != null ? _headPopCrunchClip : CoopProceduralGoreSfx.GetHeadPopCrunchClip();
            _resolvedLimbSeverClip = _limbSeverClip != null ? _limbSeverClip : CoopProceduralGoreSfx.GetLimbSeverClip();

            _initialized = true;
        }

        public void RebindHeadAndNeck()
        {
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);

            _headTransform = null;
            _neckSocket = null;

            if (_animator != null && _animator.isHuman)
            {
                _headTransform = _animator.GetBoneTransform(HumanBodyBones.Head);
                _neckSocket = _animator.GetBoneTransform(HumanBodyBones.Neck);
                if (_neckSocket == null)
                    _neckSocket = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }

            if (_headTransform == null)
                _headTransform = FindChildNamed(transform, "Head");
            if (_headTransform == null)
                _headTransform = FindChildNamed(transform, "Hitbox_Head");

            if (_neckSocket == null && _headTransform != null && _headTransform.parent != null)
                _neckSocket = _headTransform.parent;
            if (_neckSocket == null)
                _neckSocket = transform;

            if (_headTransform != null)
            {
                Vector3 hs = _headTransform.localScale;
                _initialHeadScale = hs.sqrMagnitude > 0.0001f ? hs : Vector3.one;
                _headRenderers = _headTransform.GetComponentsInChildren<Renderer>(true);
            }
            else
            {
                _initialHeadScale = Vector3.one;
                _headRenderers = System.Array.Empty<Renderer>();
            }
        }

        public void BindHeadAndNeckForTesting(
            Transform headTransform,
            Transform neckSocket,
            CoopZombieEyeGlowController eyeGlow = null)
        {
            EnsureInitialized();
            _headTransform = headTransform;
            _neckSocket = neckSocket != null ? neckSocket : (headTransform != null && headTransform.parent != null ? headTransform.parent : transform);
            if (eyeGlow != null)
                _eyeGlowController = eyeGlow;

            if (_headTransform != null)
            {
                Vector3 hs = _headTransform.localScale;
                _initialHeadScale = hs.sqrMagnitude > 0.0001f ? hs : Vector3.one;
                _headRenderers = _headTransform.GetComponentsInChildren<Renderer>(true);
            }
            else
            {
                _headRenderers = System.Array.Empty<Renderer>();
            }
        }

        public DismembermentPlan ExecuteDismemberment(
            HitZoneKind zoneKind,
            bool isFatal,
            bool isLimbSever,
            Vector3 impactWorldPos,
            Vector3 bulletDirectionWorld,
            string weaponId,
            bool isLocalShooter,
            CoopProceduralViewModelAnimator localViewModel = null)
        {
            ZombieHitZone zone = ZombieHitReactionState.MapHitZoneKind(zoneKind);
            return ExecuteDismemberment(
                zone,
                isFatal,
                isLimbSever,
                impactWorldPos,
                bulletDirectionWorld,
                weaponId,
                isLocalShooter,
                localViewModel);
        }

        public DismembermentPlan ExecuteDismemberment(
            ZombieHitZone zone,
            bool isFatal,
            bool isLimbSever,
            Vector3 impactWorldPos,
            Vector3 bulletDirectionWorld,
            string weaponId,
            bool isLocalShooter,
            CoopProceduralViewModelAnimator localViewModel = null)
        {
            EnsureInitialized();

            Camera cam = Camera.main;
            float distToCam = cam != null ? Vector3.Distance(cam.transform.position, impactWorldPos) : float.PositiveInfinity;
            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;

            DismembermentPlan plan = DismembermentFeelCalculator.EvaluatePlan(
                zone,
                isFatal,
                isLimbSever,
                distToCam,
                reducedGore);

            LastPlan = plan;
            if (plan.Mode == DismembermentMode.None)
                return plan;

            LastCompactPayload = CompactDismemberPayload.Pack(zone, plan.Mode, bulletDirectionWorld);
            CoopGoreVfxPool pool = CoopGoreVfxPool.EnsureInstance();
            float baseSpeed = DismembermentFeelCalculator.GetWeaponBaseEjectionSpeed(weaponId);
            uint seed = NextSeed();

            if (plan.Mode == DismembermentMode.HeadPopExplosion)
            {
                HeadPopCount++;

                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                if (_eyeGlowController != null)
                {
                    _eyeGlowController.TriggerDeathExtinguish(0f);
                    _eyeGlowController.SetHeadPopped(true);
                }

                if (!reducedGore)
                {
                    HideHeadForPop();
                    if (_neckStumpHandle < 0)
                    {
                        _neckStumpHandle = pool.AcquireStump(
                            _neckSocket != null ? _neckSocket : transform,
                            new Vector3(0f, 0.04f, 0f),
                            new Vector3(0.22f, 0.14f, 0.22f),
                            withArterialSpurt: true);
                    }
                    pool.SpawnGibBurst(impactWorldPos, bulletDirectionWorld, plan.GibCount, baseSpeed, transform.position.y, seed);
                    pool.SpawnBloodLayers(impactWorldPos, bulletDirectionWorld, isHeadPop: true, reducedGore: false);
                    pool.ProjectBloodDecal(impactWorldPos, bulletDirectionWorld, sizeScale: 1.25f);

                    if (CoopExpandingBloodDecalPool.Instance != null)
                    {
                        Vector3 exitDir = bulletDirectionWorld.sqrMagnitude > 0.0001f
                            ? bulletDirectionWorld.normalized
                            : Vector3.forward;
                        CoopExpandingBloodDecalPool.Instance.ScheduleBallisticBloodSpray(
                            impactWorldPos,
                            exitDir * 9.5f + Vector3.up * 1.05f,
                            rayCount: 4,
                            severity01: 1.0f,
                            seed: seed);
                    }
                }
                else
                {
                    pool.SpawnBloodLayers(impactWorldPos, bulletDirectionWorld, isHeadPop: true, reducedGore: true);
                }

                PlayGoreAudio(_resolvedHeadPopClip, isLocalShooter, volume: 0.90f);

                if (isLocalShooter && plan.MicroHitstopSec > 0f && localViewModel != null)
                    localViewModel.TriggerMicroHitstop(plan.MicroHitstopSec);

                if (isFatal
                    && isLocalShooter
                    && distToCam < VisceralBloodPersistenceDomain.LensMaxTriggerDistanceMeters
                    && plan.LensDropletCount > 0
                    && CoopLensBloodSplatterHud.ActiveInstance != null)
                {
                    CoopLensBloodSplatterHud.ActiveInstance.TriggerSplatter(plan.LensDropletCount, plan.LensBloodIntensity);
                }
            }
            else if (plan.Mode == DismembermentMode.LimbSever)
            {
                LimbSeverCount++;
                if (!reducedGore)
                {
                    int limbIdx = MapLimbSlotIndex(zone);
                    if (limbIdx >= 0 && _limbStumpHandles[limbIdx] < 0)
                    {
                        Transform limbSocket = ResolveLimbSocket(zone);
                        _limbStumpHandles[limbIdx] = pool.AcquireStump(
                            limbSocket,
                            Vector3.zero,
                            new Vector3(0.14f, 0.12f, 0.14f),
                            withArterialSpurt: false);
                    }
                    pool.SpawnGibBurst(impactWorldPos, bulletDirectionWorld, plan.GibCount, baseSpeed, transform.position.y, seed);
                    pool.SpawnBloodLayers(impactWorldPos, bulletDirectionWorld, isHeadPop: false, reducedGore: false);
                    pool.ProjectBloodDecal(impactWorldPos, bulletDirectionWorld, sizeScale: 0.90f);

                    if (CoopExpandingBloodDecalPool.Instance != null)
                    {
                        Vector3 exitDir = bulletDirectionWorld.sqrMagnitude > 0.0001f
                            ? bulletDirectionWorld.normalized
                            : Vector3.forward;
                        CoopExpandingBloodDecalPool.Instance.ScheduleBallisticBloodSpray(
                            impactWorldPos,
                            exitDir * 7.2f + Vector3.up * 0.70f,
                            rayCount: 2,
                            severity01: 0.75f,
                            seed: seed);
                    }
                }
                else
                {
                    pool.SpawnBloodLayers(impactWorldPos, bulletDirectionWorld, isHeadPop: false, reducedGore: true);
                }

                PlayGoreAudio(_resolvedLimbSeverClip, isLocalShooter, volume: 0.78f);
            }

            return plan;
        }

        public void ResetForPool()
        {
            ResetForPoolInternal(deferReparent: false);
        }

        private void ResetForPoolInternal(bool deferReparent)
        {
            if (_headHidden && _headTransform != null)
                _headTransform.localScale = _initialHeadScale.sqrMagnitude > 0.0001f ? _initialHeadScale : Vector3.one;

            if (_headRenderers != null)
            {
                for (int i = 0; i < _headRenderers.Length; i++)
                {
                    if (_headRenderers[i] != null && (_eyeGlowController == null || !_eyeGlowController.OwnsRenderer(_headRenderers[i])))
                        _headRenderers[i].enabled = true;
                }
            }
            _headHidden = false;

            CoopGoreVfxPool pool = CoopGoreVfxPool.Instance;
            if (pool != null)
            {
                if (_neckStumpHandle >= 0)
                {
                    pool.ReleaseStump(_neckStumpHandle, deferReparent);
                    _neckStumpHandle = -1;
                }

                for (int i = 0; i < _limbStumpHandles.Length; i++)
                {
                    if (_limbStumpHandles[i] >= 0)
                    {
                        pool.ReleaseStump(_limbStumpHandles[i], deferReparent);
                        _limbStumpHandles[i] = -1;
                    }
                }
            }
            else
            {
                _neckStumpHandle = -1;
                for (int i = 0; i < _limbStumpHandles.Length; i++)
                    _limbStumpHandles[i] = -1;
            }
        }

        private void HideHeadForPop()
        {
            _headHidden = true;
            if (_headTransform != null)
                _headTransform.localScale = Vector3.zero;

            if (_headRenderers != null)
            {
                for (int i = 0; i < _headRenderers.Length; i++)
                {
                    if (_headRenderers[i] != null)
                        _headRenderers[i].enabled = false;
                }
            }
        }

        private void PlayGoreAudio(AudioClip clip, bool isLocalShooter, float volume)
        {
            if (clip == null)
                return;

            if (_spatialSource != null)
            {
                _spatialSource.pitch = 0.94f + (NextSeed() % 13u) * 0.01f;
                _spatialSource.PlayOneShot(clip, volume);
            }

            if (isLocalShooter && _localPunchSource != null)
            {
                _localPunchSource.pitch = 1.0f;
                _localPunchSource.PlayOneShot(clip, volume * 0.45f);
            }
        }

        private Transform ResolveLimbSocket(ZombieHitZone zone)
        {
            if (_animator != null && _animator.isHuman)
            {
                HumanBodyBones bone = HumanBodyBones.Chest;
                switch (zone)
                {
                    case ZombieHitZone.LeftArm: bone = HumanBodyBones.LeftUpperArm; break;
                    case ZombieHitZone.RightArm: bone = HumanBodyBones.RightUpperArm; break;
                    case ZombieHitZone.Legs: bone = HumanBodyBones.LeftUpperLeg; break;
                }
                Transform tr = _animator.GetBoneTransform(bone);
                if (tr != null)
                    return tr;
            }
            return transform;
        }

        private static int MapLimbSlotIndex(ZombieHitZone zone)
        {
            switch (zone)
            {
                case ZombieHitZone.LeftArm: return 0;
                case ZombieHitZone.RightArm: return 1;
                case ZombieHitZone.Legs: return 2;
                default: return 3;
            }
        }

        private uint NextSeed()
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            return _rngSeed;
        }

        private static Transform FindChildNamed(Transform root, string targetName)
        {
            if (root == null)
                return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform nested = FindChildNamed(child, targetName);
                if (nested != null)
                    return nested;
            }

            return null;
        }
    }
}
