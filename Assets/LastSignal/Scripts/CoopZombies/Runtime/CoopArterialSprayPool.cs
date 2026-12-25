using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-03 WP-02: Pre-warmed 10-slot stump-attached pressurized arterial blood fountain pool
    /// (plus 4 subtle neutral mist slots for Reduced Gore). Parents emitters directly to severed stump
    /// transforms so fountains track stumbling headless zombies and rolling ragdolls with 0 B/frame GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopArterialSprayPool : MonoBehaviour
    {
        public const int PoolCapacity = 10;
        public const int ReducedMistCapacity = 4;

        private struct FountainSlot
        {
            public GameObject Go;
            public Transform Tr;
            public ParticleSystem Ps;
            public ParticleSystem.MainModule Main;
            public ParticleSystem.EmissionModule Emission;
            public Transform AttachedStump;
            public float ElapsedSec;
            public float DurationSec;
            public float CurrentPressure;
            public float DripAccumSec;
            public bool Active;
            public bool PendingReparent;
            public int AcquiredOrder;
        }

        public static CoopArterialSprayPool Instance { get; private set; }

        private readonly FountainSlot[] _fountains = new FountainSlot[PoolCapacity];
        private readonly ParticleSystem[] _reducedMists = new ParticleSystem[ReducedMistCapacity];

        private Transform _poolRoot;
        private Material _bloodParticleMat;
        private Material _reducedMistMat;
        private Texture2D _mistTex;
        private bool _prewarmed;
        private int _acquireSequence;
        private int _pendingReparentCount;
        private int _nextMistIndex;
        private int _lastManualFrame = -1;

        public bool IsPrewarmed => _prewarmed;
        public int ActiveFountainCount { get; private set; }
        public int TotalFountainsTriggered { get; private set; }
        public int TotalReducedMistBursts { get; private set; }

        public static CoopArterialSprayPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopArterialSprayPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopArterialSprayPool");
                Instance = go.AddComponent<CoopArterialSprayPool>();
            }
            Instance.EnsurePrewarmed();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            else if (!ReferenceEquals(Instance, this))
            {
                Destroy(gameObject);
                return;
            }

            EnsurePrewarmed();
        }

        private void OnEnable()
        {
            CoopGoreSettings.ReducedGoreChanged += HandleReducedGoreChanged;
        }

        private void OnDisable()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ReleaseAll(deferReparent: true);
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ReleaseAll(deferReparent: true);
            CleanupAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualFrame == Time.frameCount)
                return;

            StepPool(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            BuildMaterials();

            var rootGo = new GameObject("ArterialSprayPoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < PoolCapacity; i++)
                CreateFountainSlot(i);

            for (int i = 0; i < ReducedMistCapacity; i++)
            {
                var go = new GameObject("ReducedGoreMist_" + i);
                go.SetActive(false);
                go.transform.SetParent(_poolRoot, false);

                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.35f;
                main.startLifetime = 0.25f;
                main.startSpeed = 1.4f;
                main.startSize = 0.16f;
                main.maxParticles = 12;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new Color(0.22f, 0.22f, 0.24f, 0.55f);

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });

                var psr = go.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = _reducedMistMat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _reducedMists[i] = ps;
            }

            ActiveFountainCount = 0;
            _pendingReparentCount = 0;
            _prewarmed = true;
        }

        private void CreateFountainSlot(int index)
        {
            var go = new GameObject("ArterialFountain_" + index);
            go.SetActive(false);
            go.transform.SetParent(_poolRoot, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = GoreAudioVfxDomain.DefaultArterialDurationSec;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.68f);
            main.startSpeed = 5.4f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.115f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1.85f;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.68f, 0.58f, 0.58f, 0.94f),
                new Color(1.00f, 0.92f, 0.92f, 0.98f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 78f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 19f;
            shape.radius = 0.04f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.85f;
            noise.frequency = 3.2f;
            noise.scrollSpeed = 1.8f;
            noise.octaveCount = 2;

            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(ps);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _bloodParticleMat;
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.028f;
            psr.lengthScale = 1.35f;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _fountains[index] = new FountainSlot
            {
                Go = go,
                Tr = go.transform,
                Ps = ps,
                Main = main,
                Emission = emission,
                AttachedStump = null,
                ElapsedSec = 0f,
                DurationSec = GoreAudioVfxDomain.DefaultArterialDurationSec,
                CurrentPressure = 0f,
                DripAccumSec = 0f,
                Active = false,
                PendingReparent = false,
                AcquiredOrder = 0
            };
        }

        private void FlushPendingReparents()
        {
            if (_pendingReparentCount <= 0)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref FountainSlot slot = ref _fountains[i];
                if (!slot.PendingReparent)
                    continue;

                slot.PendingReparent = false;
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                    if (slot.Go != null)
                        slot.Go.SetActive(false);
                }
            }

            _pendingReparentCount = 0;
        }

        public int AcquireArterialFountain(
            Transform stumpTransform,
            Vector3 fallbackWorldPos,
            Vector3 fallbackForward,
            bool? reducedGoreOverride = null)
        {
            EnsurePrewarmed();
            FlushPendingReparents();

            bool reducedGore = reducedGoreOverride ?? CoopGoreSettings.ReducedGoreEnabled;
            if (reducedGore)
            {
                ParticleSystem mist = _reducedMists[_nextMistIndex];
                _nextMistIndex = (_nextMistIndex + 1) % ReducedMistCapacity;
                if (mist != null)
                {
                    mist.transform.position = stumpTransform != null ? stumpTransform.position : fallbackWorldPos;
                    mist.gameObject.SetActive(true);
                    mist.Play(true);
                }
                TotalReducedMistBursts++;
                return -1;
            }

            int chosenSlot = -1;
            int oldestOrder = int.MaxValue;
            int oldestSlot = 0;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (!_fountains[i].Active)
                {
                    chosenSlot = i;
                    break;
                }

                if (_fountains[i].AcquiredOrder < oldestOrder)
                {
                    oldestOrder = _fountains[i].AcquiredOrder;
                    oldestSlot = i;
                }
            }

            if (chosenSlot < 0)
            {
                chosenSlot = oldestSlot;
                ReleaseFountainInternal(chosenSlot, deferReparent: false);
            }

            if (_fountains[chosenSlot].Go == null || _fountains[chosenSlot].Tr == null)
                CreateFountainSlot(chosenSlot);

            ref FountainSlot slot = ref _fountains[chosenSlot];
            slot.PendingReparent = false;
            slot.AttachedStump = stumpTransform;
            if (stumpTransform != null)
            {
                slot.Tr.SetParent(stumpTransform, false);
                slot.Tr.localPosition = new Vector3(0f, 0.04f, 0f);
                float pitchJitter = -90f + ((_acquireSequence % 5) - 2) * 7f;
                float yawJitter = ((_acquireSequence * 47) % 60) - 30f;
                slot.Tr.localRotation = Quaternion.Euler(pitchJitter, yawJitter, 0f);
            }
            else
            {
                slot.Tr.SetParent(_poolRoot, false);
                Vector3 fwd = fallbackForward.sqrMagnitude > 0.0001f ? fallbackForward.normalized : Vector3.up;
                slot.Tr.SetPositionAndRotation(fallbackWorldPos, Quaternion.LookRotation(fwd, Vector3.up));
            }

            slot.ElapsedSec = 0f;
            slot.DurationSec = GoreAudioVfxDomain.DefaultArterialDurationSec;
            slot.CurrentPressure = GoreAudioVfxDomain.EvaluateArterialPressure(0f, slot.DurationSec);
            slot.DripAccumSec = 0f;
            slot.Active = true;
            slot.AcquiredOrder = ++_acquireSequence;

            slot.Emission.rateOverTimeMultiplier = 85f * slot.CurrentPressure;
            slot.Main.startSpeedMultiplier = 5.4f * (0.40f + 0.60f * slot.CurrentPressure);

            slot.Go.SetActive(true);
            slot.Ps.Clear(true);
            slot.Ps.Play(true);

            ActiveFountainCount++;
            TotalFountainsTriggered++;
            return chosenSlot;
        }

        public Transform GetEmitterTransform(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return null;
            return _fountains[handle].Active ? _fountains[handle].Tr : null;
        }

        public float GetSlotPressure(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return 0f;
            return _fountains[handle].Active ? _fountains[handle].CurrentPressure : 0f;
        }

        public void ReleaseFountain(int handle, bool deferReparent = false)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return;
            ReleaseFountainInternal(handle, deferReparent);
        }

        public void ReleaseAll(bool deferReparent = false)
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_fountains[i].Active)
                    ReleaseFountainInternal(i, deferReparent);
            }
            ActiveFountainCount = 0;
        }

        public void StepPool(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_prewarmed)
                return;

            FlushPendingReparents();

            if (ActiveFountainCount <= 0)
                return;

            float clampedDt = GoreAudioVfxDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref FountainSlot slot = ref _fountains[i];
                if (!slot.Active)
                    continue;

                if (slot.Go == null || slot.Tr == null ||
                    (slot.AttachedStump != null && !slot.AttachedStump.gameObject.activeInHierarchy))
                {
                    ReleaseFountainInternal(i, deferReparent: false);
                    continue;
                }

                slot.ElapsedSec += clampedDt;
                if (slot.ElapsedSec >= slot.DurationSec)
                {
                    ReleaseFountainInternal(i, deferReparent: false);
                    continue;
                }

                float pressure = GoreAudioVfxDomain.EvaluateArterialPressure(slot.ElapsedSec, slot.DurationSec);
                slot.CurrentPressure = pressure;
                slot.Emission.rateOverTimeMultiplier = 85f * pressure;
                slot.Main.startSpeedMultiplier = 5.4f * (0.40f + 0.60f * pressure);

                if (pressure > 0.18f && !CoopGoreSettings.ReducedGoreEnabled)
                {
                    slot.DripAccumSec += clampedDt;
                    if (slot.DripAccumSec >= 0.24f)
                    {
                        slot.DripAccumSec -= 0.24f;
                        CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
                        if (decalPool != null)
                        {
                            Vector3 sprayFwd = slot.Tr.forward;
                            Vector3 landOrigin = slot.Tr.position + sprayFwd * (0.40f + pressure * 1.0f);
                            decalPool.SpawnGroundBloodSplatterCluster(landOrigin, sprayFwd, dropletCount: 1, spreadRadiusM: 0.45f);
                        }
                    }
                }
            }
        }

        private void ReleaseFountainInternal(int index, bool deferReparent)
        {
            ref FountainSlot slot = ref _fountains[index];
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.AttachedStump = null;
            slot.CurrentPressure = 0f;

            if (slot.Ps != null)
                slot.Ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (deferReparent)
            {
                if (!slot.PendingReparent && slot.Tr != null && slot.Tr.parent != _poolRoot)
                {
                    slot.PendingReparent = true;
                    _pendingReparentCount++;
                }
            }
            else
            {
                if (slot.PendingReparent)
                {
                    slot.PendingReparent = false;
                    _pendingReparentCount = Mathf.Max(0, _pendingReparentCount - 1);
                }
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                }
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            if (ActiveFountainCount > 0)
                ActiveFountainCount--;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ReleaseAll();
        }

        private void BuildMaterials()
        {
            Texture2D atlas = CoopBloodAssetLibrary.GetSplatterAtlas4x4();
            Texture2D sprayTex;
            if (atlas != null)
            {
                _mistTex = BuildSoftMistTex();
                sprayTex = atlas;
            }
            else
            {
                _mistTex = BuildSoftMistTex();
                sprayTex = _mistTex;
            }

            _bloodParticleMat = CoopBloodAssetLibrary.CreateLitBloodParticleMaterial(
                "SGore03_ArterialSprayMat",
                sprayTex,
                smoothness: 0.90f,
                ambientFloor: 0.20f);

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");

            Color mistCol = new Color(0.24f, 0.24f, 0.26f, 0.55f);
            _reducedMistMat = CreateConfiguredParticleMaterial(particleShader, "SGore03_ReducedMistMat", _mistTex, mistCol);
        }

        private static Texture2D BuildSoftMistTex()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false)
            {
                name = "SGore03_ArterialTex",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = 15.5f;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float alpha = r < 0.9f ? Mathf.SmoothStep(0f, 1f, 1.0f - (r / 0.9f)) : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Material CreateConfiguredParticleMaterial(Shader shader, string matName, Texture2D tex, Color col)
        {
            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };
            mat.mainTexture = tex;
            mat.color = col;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private void CleanupAssets()
        {
            DestroyUnityObj(ref _bloodParticleMat);
            DestroyUnityObj(ref _reducedMistMat);
            DestroyUnityObj(ref _mistTex);
            _prewarmed = false;
        }

        private static void DestroyUnityObj<T>(ref T obj) where T : Object
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
            obj = null;
        }
    }
}
