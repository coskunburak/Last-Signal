using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pre-instantiated, 0 B/frame GC Layer 29 CrowbarLowPoly quick-melee swing presenter.
    /// Resolves VM_Crowbar_Proxy via CoopPolygonThemeCatalog (or procedural fallback), hides the
    /// active firearm during the diagonal slash arc, and restores it cleanly when done or canceled.
    /// </summary>
    public sealed class CoopCrowbarSwingPresenter : MonoBehaviour
    {
        private Transform _weaponHolder;
        private GameObject _crowbarViewModel;
        private Transform _crowbarTransform;

        private float _swingDuration;
        private float _swingElapsed;
        private bool _isSwinging;

        private static readonly Vector3 StartLocalPos = new Vector3(0.32f, -0.02f, 0.24f);
        private static readonly Vector3 StrikeLocalPos = new Vector3(-0.08f, -0.14f, 0.42f);
        private static readonly Vector3 EndLocalPos = new Vector3(-0.26f, -0.28f, 0.30f);

        private static readonly Quaternion StartLocalRot = Quaternion.Euler(-28f, 36f, -35f);
        private static readonly Quaternion StrikeLocalRot = Quaternion.Euler(44f, -28f, 52f);
        private static readonly Quaternion EndLocalRot = Quaternion.Euler(60f, -54f, 68f);

        public bool IsSwinging => _isSwinging;
        public GameObject CrowbarViewModel => _crowbarViewModel;
        public float SwingProgress01 => _isSwinging && _swingDuration > 0f
            ? Mathf.Clamp01(_swingElapsed / _swingDuration)
            : 0f;

        public void Initialize(Transform weaponHolder, CoopPolygonThemeCatalog catalog)
        {
            _weaponHolder = weaponHolder;
            if (_weaponHolder == null || _crowbarViewModel != null)
                return;

            GameObject prefab = catalog != null
                ? catalog.GetWeaponViewModel(new WeaponId(BalanceCatalog.QuickMeleeWeaponId))
                : null;

            if (prefab != null)
            {
                _crowbarViewModel = Instantiate(prefab, _weaponHolder, false);
                _crowbarViewModel.name = "VM_QuickMelee_Crowbar";
            }
            else
            {
                _crowbarViewModel = CreateProceduralFallbackCrowbar(_weaponHolder, catalog);
            }

            _crowbarTransform = _crowbarViewModel.transform;
            _crowbarTransform.localPosition = Vector3.zero;
            _crowbarTransform.localRotation = Quaternion.identity;
            _crowbarTransform.localScale = Vector3.one;

            CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(_crowbarViewModel);
            SyncCrowbarLayerToWeaponHolder();
            _crowbarViewModel.SetActive(false);
        }

        private void SyncCrowbarLayerToWeaponHolder()
        {
            if (_crowbarTransform == null || _weaponHolder == null)
                return;

            int holderLayer = _weaponHolder.gameObject.layer;
            if (holderLayer >= 8 && holderLayer != CoopWeaponViewModelRig.ViewModelLayer)
                CoopDualRigLayers.ApplyLayerRecursive(_crowbarTransform, holderLayer);
        }

        public void BeginSwing(float durationSeconds, GameObject activeFirearmViewModel)
        {
            if (_crowbarViewModel == null && _weaponHolder != null)
                Initialize(_weaponHolder, null);

            _swingDuration = Mathf.Max(0.12f, durationSeconds);
            _swingElapsed = 0f;
            _isSwinging = true;

            if (activeFirearmViewModel != null && activeFirearmViewModel.activeSelf)
                activeFirearmViewModel.SetActive(false);

            if (_crowbarViewModel != null)
            {
                SyncCrowbarLayerToWeaponHolder();
                _crowbarViewModel.SetActive(true);
                ApplyPose(0f);
            }
        }

        public void TickSwing(float dt, GameObject activeFirearmViewModel)
        {
            if (!_isSwinging || dt <= 0f)
                return;

            _swingElapsed += dt;
            float t = _swingDuration > 0f ? Mathf.Clamp01(_swingElapsed / _swingDuration) : 1f;
            ApplyPose(t);

            if (t >= 1f)
                FinishSwing(activeFirearmViewModel);
        }

        public void CancelSwing(GameObject activeFirearmViewModel)
        {
            if (!_isSwinging)
                return;

            FinishSwing(activeFirearmViewModel);
        }

        private void FinishSwing(GameObject activeFirearmViewModel)
        {
            _isSwinging = false;
            _swingElapsed = 0f;

            if (_crowbarViewModel != null && _crowbarViewModel.activeSelf)
                _crowbarViewModel.SetActive(false);

            if (activeFirearmViewModel != null && !activeFirearmViewModel.activeSelf)
                activeFirearmViewModel.SetActive(true);
        }

        private void ApplyPose(float progress01)
        {
            if (_crowbarTransform == null)
                return;

            // Windup (0..0.22) -> Diagonal Slash (0.22..0.55) -> Retract (0.55..1.0)
            if (progress01 < 0.22f)
            {
                float u = progress01 / 0.22f;
                float smooth = u * u * (3f - 2f * u);
                _crowbarTransform.localPosition = Vector3.Lerp(EndLocalPos, StartLocalPos, smooth);
                _crowbarTransform.localRotation = Quaternion.Slerp(EndLocalRot, StartLocalRot, smooth);
            }
            else if (progress01 < 0.55f)
            {
                float u = (progress01 - 0.22f) / 0.33f;
                float smooth = 1f - (1f - u) * (1f - u);
                _crowbarTransform.localPosition = Vector3.Lerp(StartLocalPos, StrikeLocalPos, smooth);
                _crowbarTransform.localRotation = Quaternion.Slerp(StartLocalRot, StrikeLocalRot, smooth);
            }
            else
            {
                float u = (progress01 - 0.55f) / 0.45f;
                float smooth = u * u * (3f - 2f * u);
                _crowbarTransform.localPosition = Vector3.Lerp(StrikeLocalPos, EndLocalPos, smooth);
                _crowbarTransform.localRotation = Quaternion.Slerp(StrikeLocalRot, EndLocalRot, smooth);
            }
        }

        private static GameObject CreateProceduralFallbackCrowbar(Transform parent, CoopPolygonThemeCatalog catalog)
        {
            var root = new GameObject("VM_QuickMelee_Crowbar");
            root.transform.SetParent(parent, false);

            Material steel = catalog != null
                ? catalog.CreateRuntimeLitMaterial(new Color(0.32f, 0.36f, 0.40f), 0.55f)
                : null;
            Material red = catalog != null
                ? catalog.CreateRuntimeLitMaterial(new Color(0.72f, 0.16f, 0.14f), 0.25f)
                : null;

            CreateBar(root.transform, "Shaft", new Vector3(0f, 0f, 0.16f), Vector3.zero, new Vector3(0.032f, 0.032f, 0.56f), steel);
            CreateBar(root.transform, "Grip", new Vector3(0f, 0f, -0.02f), Vector3.zero, new Vector3(0.038f, 0.038f, 0.18f), red);
            CreateBar(root.transform, "PryHead", new Vector3(0f, 0.035f, 0.45f), new Vector3(26f, 0f, 0f), new Vector3(0.034f, 0.09f, 0.11f), steel);
            return root;
        }

        private static void CreateBar(
            Transform parent,
            string partName,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material mat)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = partName;
            Collider col = part.GetComponent<Collider>();
            if (col != null)
                DestroyImmediate(col);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;
            if (mat != null)
                part.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
