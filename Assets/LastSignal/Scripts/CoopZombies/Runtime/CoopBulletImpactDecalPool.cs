using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// 96-slot pre-warmed zero-GC URP DBuffer bullet impact decal pool (80 standard + 16 cooling glow),
    /// implementing M870 shredded clustering, 4-corner edge overhang guard, cumulative spalling, and prop tracking.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBulletImpactDecalPool : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public const int StandardPoolCapacity = 80;
        public const int CoolingGlowPoolCapacity = 16;
        public const int TotalPoolCapacity = StandardPoolCapacity + CoolingGlowPoolCapacity;
        public const float DecalProjectionDepthMeters = 0.65f;
        public const float MinimumSupportedSizeMeters = 0.03f;
        public const int DefaultEdgeProbeMask = ~(1 << 2) & ~(1 << 29);

        private struct DecalSlot
        {
            public bool Active;
            public GameObject Go;
            public Transform Tr;
            public DecalProjector Projector;
            public Material SlotMaterial;
            public float AgeSec;
            public float HeatGlowDurationSec;
            public bool IsCoolingSlot;
            public BallisticSurfaceKind SurfaceKind;
            public Vector3 Position;
            public Vector3 Normal;
            public int StackedHitCount;
            public bool UpgradedToSpall;
            public bool HasFollowTarget;
            public Transform FollowTransform;
            public Vector3 FollowLocalPos;
            public Quaternion FollowLocalRot;
        }

        private readonly DecalSlot[] _standardSlots = new DecalSlot[StandardPoolCapacity];
        private readonly DecalSlot[] _coolingSlots = new DecalSlot[CoolingGlowPoolCapacity];
        private readonly RaycastHit[] _edgeProbeHits = new RaycastHit[4];

        private BulletDecalBudgetSpec _budget = BulletImpactDecalDomain.GetQualityBudget(LightingQualityPreset.High);
        private bool _prewarmed;
        private int _standardCursor;
        private int _coolingCursor;
        private bool _steppedExternally;

        private uint _lastShotgunClusterShotId;
        private Vector3 _lastShotgunClusterCenterPos;
        private bool _hasLastShotgunCluster;

        public static CoopBulletImpactDecalPool Instance { get; private set; }

        public LightingQualityPreset CurrentQualityPreset => _budget.Preset;
        public int ActiveStandardDecalCount { get; private set; }
        public int ActiveCoolingDecalCount { get; private set; }
        public int TotalActiveDecalCount => ActiveStandardDecalCount + ActiveCoolingDecalCount;
        public int TotalDecalsPlaced { get; private set; }
        public int TotalEdgeOverhangRejections { get; private set; }
        public int TotalEdgeOverhangShrinks { get; private set; }
        public int TotalCumulativeSpallUpgrades { get; private set; }
        public DecalProjector LastPlacedProjector { get; private set; }
        public Material LastPlacedCoolingMaterial { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            EnsurePrewarmed();
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            EnsurePrewarmed();
            EnsurePoolRegistered();
        }

        public bool HasActiveDecalWithMinWidth(float minWidthMeters)
        {
            for (int i = 0; i < _standardSlots.Length; i++)
            {
                if (_standardSlots[i].Active && _standardSlots[i].Projector != null &&
                    _standardSlots[i].Projector.size.x >= minWidthMeters)
                {
                    return true;
                }
            }
            for (int i = 0; i < _coolingSlots.Length; i++)
            {
                if (_coolingSlots[i].Active && _coolingSlots[i].Projector != null &&
                    _coolingSlots[i].Projector.size.x >= minWidthMeters)
                {
                    return true;
                }
            }
            return false;
        }

        public void EnsurePoolRegistered()
        {
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _coolingSlots.Length; i++)
            {
                if (_coolingSlots[i].SlotMaterial != null)
                {
                    Destroy(_coolingSlots[i].SlotMaterial);
                    _coolingSlots[i].SlotMaterial = null;
                }
            }

            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (_steppedExternally)
            {
                _steppedExternally = false;
                return;
            }

            if (TotalActiveDecalCount > 0)
                StepPoolsInternal(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;
            _prewarmed = true;

            CoopBulletImpactAssetLibrary.PrewarmAll();
            Material defaultTemplate = CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete);

            for (int i = 0; i < _standardSlots.Length; i++)
            {
                GameObject go = new GameObject($"BulletDecal_Std_{i:00}");
                go.transform.SetParent(transform, false);
                var proj = go.AddComponent<DecalProjector>();
                proj.material = defaultTemplate;
                proj.pivot = Vector3.zero;
                proj.uvScale = new Vector2(0.5f, 0.5f);
                proj.uvBias = Vector2.zero;
                proj.size = new Vector3(0.10f, 0.10f, DecalProjectionDepthMeters);
                proj.drawDistance = 60f;
                proj.startAngleFade = 65f;
                proj.endAngleFade = 88f;
                proj.fadeFactor = 1f;
                proj.enabled = false;
                go.SetActive(false);

                _standardSlots[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    IsCoolingSlot = false
                };
            }

            for (int i = 0; i < _coolingSlots.Length; i++)
            {
                GameObject go = new GameObject($"BulletDecal_Hot_{i:00}");
                go.transform.SetParent(transform, false);
                var proj = go.AddComponent<DecalProjector>();
                Material coolingMat = CoopBulletImpactAssetLibrary.CreateCoolingEmissiveMaterialInstance(
                    $"BulletImpactHotMat_{i:00}",
                    BallisticSurfaceKind.Metal,
                    isSpecialBlast: false);
                proj.material = coolingMat;
                proj.pivot = Vector3.zero;
                proj.uvScale = new Vector2(0.5f, 0.5f);
                proj.uvBias = Vector2.zero;
                proj.size = new Vector3(0.12f, 0.12f, DecalProjectionDepthMeters);
                proj.drawDistance = 60f;
                proj.startAngleFade = 65f;
                proj.endAngleFade = 88f;
                proj.fadeFactor = 1f;
                proj.enabled = false;
                go.SetActive(false);

                _coolingSlots[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    SlotMaterial = coolingMat,
                    IsCoolingSlot = true
                };
            }
        }

        public void ApplyQualityPreset(LightingQualityPreset preset)
        {
            _budget = BulletImpactDecalDomain.GetQualityBudget(preset);

            for (int i = _budget.MaxStandardDecals; i < _standardSlots.Length; i++)
            {
                if (_standardSlots[i].Active)
                    DeactivateSlot(ref _standardSlots[i]);
            }

            for (int i = _budget.MaxCoolingGlowDecals; i < _coolingSlots.Length; i++)
            {
                if (_coolingSlots[i].Active)
                    DeactivateSlot(ref _coolingSlots[i]);
            }
        }

        public void ResetAllDecals()
        {
            for (int i = 0; i < _standardSlots.Length; i++)
            {
                if (_standardSlots[i].Active)
                    DeactivateSlot(ref _standardSlots[i]);
            }
            for (int i = 0; i < _coolingSlots.Length; i++)
            {
                if (_coolingSlots[i].Active)
                    DeactivateSlot(ref _coolingSlots[i]);
            }

            _standardCursor = 0;
            _coolingCursor = 0;
            TotalDecalsPlaced = 0;
            TotalEdgeOverhangRejections = 0;
            TotalEdgeOverhangShrinks = 0;
            TotalCumulativeSpallUpgrades = 0;
            LastPlacedProjector = null;
            LastPlacedCoolingMaterial = null;
            _hasLastShotgunCluster = false;
        }

        public void StepPools(float dt)
        {
            _steppedExternally = true;
            StepPoolsInternal(dt);
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            EnsurePrewarmed();

            Vector3 normal = impact.Normal.sqrMagnitude > 0.000001f ? impact.Normal.normalized : Vector3.up;

            if (impact.Role == BallisticImpactRole.ShotgunClusterCenter)
            {
                _hasLastShotgunCluster = true;
                _lastShotgunClusterShotId = impact.ShotId;
                _lastShotgunClusterCenterPos = impact.Point;
            }
            else if (impact.Role == BallisticImpactRole.ShotgunClusterSatellite &&
                     _hasLastShotgunCluster &&
                     impact.ShotId == _lastShotgunClusterShotId)
            {
                float distSq = (impact.Point - _lastShotgunClusterCenterPos).sqrMagnitude;
                float minDist = BulletImpactDecalDomain.ShotgunSatelliteMinDistanceFromCenterMeters;
                if (distSq < minDist * minDist)
                    return;
            }

            uint seed = impact.ShotId ^ (uint)(impact.PelletIndex * 73856093) ^ (uint)((int)impact.Role * 19349663);
            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);
            BulletDecalPlan plan = BulletImpactDecalDomain.ResolveDecalPlan(
                in caliber,
                impact.SurfaceKind,
                (BulletDecalRole)(byte)impact.Role,
                impact.GrazingAngleDeg,
                seed,
                impact.AmmoMod);

            Quaternion decalRot = ComputeDecalRotation(normal, impact.IncomingDirection, impact.Role, seed);
            float width = plan.WidthMeters;
            float length = plan.LengthMeters;

            if (impact.HitCollider != null &&
                !TryFitWithinSurfaceSupport(
                    impact.HitCollider,
                    impact.Point,
                    normal,
                    decalRot,
                    ref width,
                    ref length))
            {
                return;
            }

            if (impact.Role == BallisticImpactRole.StandardEmbed &&
                impact.AttachedRigidbody == null &&
                BulletImpactDecalDomain.IsSpallEligibleSurface(impact.SurfaceKind) &&
                TryUpgradeNearbyStaticSpall(impact.Point, normal, impact.SurfaceKind))
            {
                return;
            }

            Vector3 decalPos = impact.Point + normal * 0.004f;
            BulletImpactDecalDomain.GetAtlasTileUvBias(plan.TileIndex, out float biasX, out float biasY);

            bool useCooling = plan.UseCoolingSlot && _budget.CoolingGlowEnabled && _budget.MaxCoolingGlowDecals > 0;
            if (useCooling)
            {
                int slotIdx = _coolingCursor % _budget.MaxCoolingGlowDecals;
                _coolingCursor = (_coolingCursor + 1) % _budget.MaxCoolingGlowDecals;
                ActivateSlot(
                    ref _coolingSlots[slotIdx],
                    in impact,
                    in plan,
                    decalPos,
                    decalRot,
                    normal,
                    width,
                    length,
                    biasX,
                    biasY,
                    isCooling: true);
            }
            else if (_budget.MaxStandardDecals > 0)
            {
                int slotIdx = _standardCursor % _budget.MaxStandardDecals;
                _standardCursor = (_standardCursor + 1) % _budget.MaxStandardDecals;
                ActivateSlot(
                    ref _standardSlots[slotIdx],
                    in impact,
                    in plan,
                    decalPos,
                    decalRot,
                    normal,
                    width,
                    length,
                    biasX,
                    biasY,
                    isCooling: false);
            }
        }

        private void ActivateSlot(
            ref DecalSlot slot,
            in BallisticSurfaceImpactEvent impact,
            in BulletDecalPlan plan,
            Vector3 decalPos,
            Quaternion decalRot,
            Vector3 normal,
            float width,
            float length,
            float biasX,
            float biasY,
            bool isCooling)
        {
            if (!slot.Active)
            {
                slot.Active = true;
                if (isCooling)
                    ActiveCoolingDecalCount++;
                else
                    ActiveStandardDecalCount++;
            }

            Material template = GetTemplateForAtlasCategory(plan.AtlasCategory);
            if (isCooling && slot.SlotMaterial != null)
            {
                if (template != null)
                {
                    slot.SlotMaterial.SetTexture(
                        CoopBulletImpactAssetLibrary.BaseMapId,
                        template.GetTexture(CoopBulletImpactAssetLibrary.BaseMapId));
                    slot.SlotMaterial.SetTexture(
                        CoopBulletImpactAssetLibrary.NormalMapId,
                        template.GetTexture(CoopBulletImpactAssetLibrary.NormalMapId));
                    slot.SlotMaterial.SetTexture(
                        CoopBulletImpactAssetLibrary.MaskMapId,
                        template.GetTexture(CoopBulletImpactAssetLibrary.MaskMapId));
                    slot.SlotMaterial.SetFloat(
                        CoopBulletImpactAssetLibrary.NormalStrengthId,
                        template.GetFloat(CoopBulletImpactAssetLibrary.NormalStrengthId));
                    slot.SlotMaterial.SetFloat(
                        CoopBulletImpactAssetLibrary.SmoothnessMinId,
                        template.GetFloat(CoopBulletImpactAssetLibrary.SmoothnessMinId));
                    slot.SlotMaterial.SetFloat(
                        CoopBulletImpactAssetLibrary.SmoothnessMaxId,
                        template.GetFloat(CoopBulletImpactAssetLibrary.SmoothnessMaxId));
                }

                Color glowColor = plan.IsCyanArcGlow
                    ? new Color(0.45f, 2.40f, 3.80f, 1f)
                    : new Color(3.20f, 1.05f, 0.22f, 1f);
                slot.SlotMaterial.SetColor(CoopBulletImpactAssetLibrary.HeatGlowColorId, glowColor);
                slot.SlotMaterial.SetFloat(CoopBulletImpactAssetLibrary.HeatGlowIntensityId, 1.0f);
                slot.Projector.material = slot.SlotMaterial;
                LastPlacedCoolingMaterial = slot.SlotMaterial;
            }
            else
            {
                slot.Projector.material = template;
            }

            slot.AgeSec = 0f;
            slot.HeatGlowDurationSec = plan.HeatGlowDurationSec;
            slot.SurfaceKind = impact.SurfaceKind;
            slot.Position = decalPos;
            slot.Normal = normal;
            slot.StackedHitCount = 1;
            slot.UpgradedToSpall = false;

            slot.Tr.SetPositionAndRotation(decalPos, decalRot);
            slot.Projector.uvBias = new Vector2(biasX, biasY);
            slot.Projector.size = new Vector3(width, length, DecalProjectionDepthMeters);
            slot.Projector.fadeFactor = 1f;
            slot.Projector.enabled = true;
            slot.Go.SetActive(true);

            if (impact.AttachedRigidbody != null && impact.HitCollider != null)
            {
                Transform targetTr = impact.HitCollider.transform;
                slot.HasFollowTarget = true;
                slot.FollowTransform = targetTr;
                slot.FollowLocalPos = targetTr.InverseTransformPoint(decalPos);
                slot.FollowLocalRot = Quaternion.Inverse(targetTr.rotation) * decalRot;
            }
            else
            {
                slot.HasFollowTarget = false;
                slot.FollowTransform = null;
            }

            LastPlacedProjector = slot.Projector;
            TotalDecalsPlaced++;
        }

        private bool TryUpgradeNearbyStaticSpall(
            Vector3 hitPoint,
            Vector3 hitNormal,
            BallisticSurfaceKind surface)
        {
            float maxDistSq = BulletImpactDecalDomain.CumulativeSpallRadiusMeters *
                              BulletImpactDecalDomain.CumulativeSpallRadiusMeters;
            int limit = Mathf.Min(_budget.MaxStandardDecals, _standardSlots.Length);

            for (int i = 0; i < limit; i++)
            {
                if (!_standardSlots[i].Active || _standardSlots[i].HasFollowTarget)
                    continue;
                if (!BulletImpactDecalDomain.IsSpallEligibleSurface(_standardSlots[i].SurfaceKind))
                    continue;
                if (Vector3.Dot(_standardSlots[i].Normal, hitNormal) < 0.90f)
                    continue;
                if ((_standardSlots[i].Position - hitPoint).sqrMagnitude > maxDistSq)
                    continue;

                _standardSlots[i].StackedHitCount++;
                _standardSlots[i].AgeSec = 0f;
                _standardSlots[i].Projector.fadeFactor = 1f;

                if (_standardSlots[i].StackedHitCount >= BulletImpactDecalDomain.CumulativeSpallThresholdHits)
                {
                    BulletImpactDecalDomain.GetAtlasTileUvBias(
                        BulletImpactDecalDomain.CumulativeConcreteSpallTileIndex,
                        out float biasX,
                        out float biasY);
                    _standardSlots[i].Projector.uvBias = new Vector2(biasX, biasY);

                    Vector3 currentSize = _standardSlots[i].Projector.size;
                    float newWidth = BulletImpactDecalDomain.ComputeUpgradedSpallDiameter(currentSize.x);
                    float newLength = BulletImpactDecalDomain.ComputeUpgradedSpallDiameter(currentSize.y);
                    _standardSlots[i].Projector.size = new Vector3(newWidth, newLength, DecalProjectionDepthMeters);

                    if (!_standardSlots[i].UpgradedToSpall)
                    {
                        _standardSlots[i].UpgradedToSpall = true;
                        TotalCumulativeSpallUpgrades++;
                    }
                }

                return true;
            }

            return false;
        }

        private bool TryFitWithinSurfaceSupport(
            Collider hitCollider,
            Vector3 hitPoint,
            Vector3 hitNormal,
            Quaternion decalRot,
            ref float width,
            ref float length)
        {
            if (width <= 0.08f && length <= 0.08f)
                return true;

            int supportedCorners = CountSupportedCorners(hitCollider, hitPoint, hitNormal, decalRot, width, length);
            if (supportedCorners >= 3)
                return true;

            if (supportedCorners >= 1)
            {
                float shrunkW = width * 0.65f;
                float shrunkL = length * 0.65f;
                if (shrunkW >= MinimumSupportedSizeMeters && shrunkL >= MinimumSupportedSizeMeters)
                {
                    int verified = CountSupportedCorners(hitCollider, hitPoint, hitNormal, decalRot, shrunkW, shrunkL);
                    if (verified >= 3)
                    {
                        width = shrunkW;
                        length = shrunkL;
                        TotalEdgeOverhangShrinks++;
                        return true;
                    }
                }
            }

            if (width > 0.16f || length > 0.16f)
            {
                float tightW = Mathf.Min(width * 0.35f, 0.135f);
                float tightL = Mathf.Min(length * 0.35f, 0.135f);
                if (tightW >= MinimumSupportedSizeMeters && tightL >= MinimumSupportedSizeMeters)
                {
                    int verifiedTight = CountSupportedCorners(hitCollider, hitPoint, hitNormal, decalRot, tightW, tightL);
                    if (verifiedTight == 4)
                    {
                        width = tightW;
                        length = tightL;
                        TotalEdgeOverhangShrinks++;
                        return true;
                    }
                }
            }
            else if (supportedCorners >= 1 && IsCenterSupported(hitCollider, hitPoint, hitNormal))
            {
                float fallbackW = Mathf.Max(MinimumSupportedSizeMeters, width * 0.65f);
                float fallbackL = Mathf.Max(MinimumSupportedSizeMeters, length * 0.65f);
                width = fallbackW;
                length = fallbackL;
                TotalEdgeOverhangShrinks++;
                return true;
            }

            TotalEdgeOverhangRejections++;
            return false;
        }

        private bool IsCenterSupported(Collider hitCollider, Vector3 hitPoint, Vector3 hitNormal)
        {
            Vector3 centerStart = hitPoint + hitNormal * 0.12f;
            int hitCount = Physics.RaycastNonAlloc(
                centerStart, -hitNormal, _edgeProbeHits, 0.35f, DefaultEdgeProbeMask, QueryTriggerInteraction.Ignore);
            for (int h = 0; h < hitCount; h++)
            {
                if (IsSupportingSurfaceHit(hitCollider, in _edgeProbeHits[h], hitNormal))
                    return true;
            }
            return false;
        }

        private int CountSupportedCorners(
            Collider hitCollider,
            Vector3 hitPoint,
            Vector3 hitNormal,
            Quaternion decalRot,
            float width,
            float length)
        {
            float halfW = width * 0.5f;
            float halfL = length * 0.5f;
            Vector3 probeDir = -hitNormal;
            int supported = 0;

            for (int c = 0; c < 4; c++)
            {
                float sx = (c & 1) == 0 ? -halfW : halfW;
                float sy = (c & 2) == 0 ? -halfL : halfL;
                Vector3 cornerStart = hitPoint + hitNormal * 0.12f + decalRot * new Vector3(sx, sy, 0f);

                int hitCount = Physics.RaycastNonAlloc(
                    cornerStart, probeDir, _edgeProbeHits, 0.35f, DefaultEdgeProbeMask, QueryTriggerInteraction.Ignore);

                for (int h = 0; h < hitCount; h++)
                {
                    if (IsSupportingSurfaceHit(hitCollider, in _edgeProbeHits[h], hitNormal))
                    {
                        supported++;
                        break;
                    }
                }
            }

            return supported;
        }

        private static bool IsSupportingSurfaceHit(Collider hitCollider, in RaycastHit probeHit, Vector3 hitNormal)
        {
            if (probeHit.collider == null || Vector3.Dot(probeHit.normal, hitNormal) <= 0.90f)
                return false;

            if (ReferenceEquals(probeHit.collider, hitCollider))
                return true;

            return hitCollider != null &&
                   hitCollider.attachedRigidbody == null &&
                   probeHit.collider.attachedRigidbody == null;
        }

        private void StepPoolsInternal(float dt)
        {
            if (dt <= 0f)
                return;

            for (int i = 0; i < _standardSlots.Length; i++)
            {
                if (_standardSlots[i].Active)
                    StepSingleSlot(ref _standardSlots[i], dt);
            }

            for (int i = 0; i < _coolingSlots.Length; i++)
            {
                if (_coolingSlots[i].Active)
                    StepSingleSlot(ref _coolingSlots[i], dt);
            }
        }

        private void StepSingleSlot(ref DecalSlot slot, float dt)
        {
            if (slot.HasFollowTarget)
            {
                if (slot.FollowTransform == null || !slot.FollowTransform.gameObject.activeInHierarchy)
                {
                    DeactivateSlot(ref slot);
                    return;
                }

                Vector3 worldPos = slot.FollowTransform.TransformPoint(slot.FollowLocalPos);
                Quaternion worldRot = slot.FollowTransform.rotation * slot.FollowLocalRot;
                slot.Tr.SetPositionAndRotation(worldPos, worldRot);
                slot.Position = worldPos;
            }

            slot.AgeSec += dt;
            float fade = BulletImpactDecalDomain.EvaluateFadeFactor01(
                slot.AgeSec, _budget.HoldDurationSec, _budget.FadeDurationSec);

            if (fade <= 0.001f)
            {
                DeactivateSlot(ref slot);
                return;
            }

            slot.Projector.fadeFactor = fade;

            if (slot.IsCoolingSlot && slot.SlotMaterial != null)
            {
                float glow = BulletImpactDecalDomain.EvaluateHeatGlow01(slot.AgeSec, slot.HeatGlowDurationSec);
                slot.SlotMaterial.SetFloat(CoopBulletImpactAssetLibrary.HeatGlowIntensityId, glow);
            }
        }

        private void DeactivateSlot(ref DecalSlot slot)
        {
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.HasFollowTarget = false;
            slot.FollowTransform = null;
            slot.Projector.enabled = false;
            slot.Go.SetActive(false);

            if (slot.IsCoolingSlot)
            {
                if (ActiveCoolingDecalCount > 0)
                    ActiveCoolingDecalCount--;
            }
            else
            {
                if (ActiveStandardDecalCount > 0)
                    ActiveStandardDecalCount--;
            }
        }

        private static Quaternion ComputeDecalRotation(
            Vector3 normal,
            Vector3 incomingDir,
            BallisticImpactRole role,
            uint seed)
        {
            if (role == BallisticImpactRole.RicochetGouge)
            {
                Vector3 projectedTravel = Vector3.ProjectOnPlane(incomingDir, normal);
                if (projectedTravel.sqrMagnitude > 0.0001f)
                    return Quaternion.LookRotation(-normal, projectedTravel.normalized);
            }

            Vector3 refUp = Mathf.Abs(normal.y) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion baseRot = Quaternion.LookRotation(-normal, refUp);
            float rollDeg = ((seed & 0xFFu) / 255f) * 360f;
            return baseRot * Quaternion.AngleAxis(rollDeg, Vector3.forward);
        }

        private static Material GetTemplateForAtlasCategory(BulletDecalAtlasCategory category)
        {
            switch (category)
            {
                case BulletDecalAtlasCategory.SpecialBlast:
                    return CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete, isSpecialBlast: true);
                case BulletDecalAtlasCategory.Metal:
                    return CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Metal);
                case BulletDecalAtlasCategory.Wood:
                    return CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Wood);
                case BulletDecalAtlasCategory.Glass:
                    return CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Glass);
                case BulletDecalAtlasCategory.Concrete:
                default:
                    return CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete);
            }
        }
    }
}
