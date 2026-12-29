using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pooled zombie Armor Plate drop (+25 AP, auto-magnetizes within 2.5m when player AP &lt; 100).
    /// </summary>
    public sealed class CoopArmorPlatePickup : MonoBehaviour
    {
        private const float MagnetRadiusMeters = 2.5f;
        private const float CollectRadiusMeters = 1.25f;
        private const float LifetimeSeconds = 25.0f;

        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private float _remainingSeconds;
        private float _spawnTime;
        private float _baseY;
        private bool _collected;

        private Mesh _ownedFallbackMesh;
        private Material _ownedBodyMat;
        private Material _ownedTrimMat;

        private void OnDestroy()
        {
            DestroyOwnedAsset(ref _ownedFallbackMesh);
            DestroyOwnedAsset(ref _ownedBodyMat);
            DestroyOwnedAsset(ref _ownedTrimMat);
        }

        public void Spawn(Vector3 worldPos, CoopZombieMatchController match, CoopPolygonThemeCatalog catalog)
        {
            _match = match;
            _catalog = catalog;
            _remainingSeconds = LifetimeSeconds;
            _spawnTime = Time.time;
            _collected = false;
            _baseY = Mathf.Max(0.26f, worldPos.y + 0.30f);
            transform.position = new Vector3(worldPos.x, _baseY, worldPos.z);
            EnsureVisual();
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        public void ForceRecycle()
        {
            _collected = true;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_collected)
                return;

            float dt = Time.deltaTime;
            _remainingSeconds -= dt;
            if (_remainingSeconds <= 0f)
            {
                ForceRecycle();
                return;
            }

            transform.Rotate(0f, 72f * dt, 0f, Space.Self);

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            bool magnetized = false;
            if (player != null && player.CurrentArmor < BalanceCatalog.MaxArmorPoints - 1e-3f)
            {
                Vector3 delta = player.transform.position - transform.position;
                float dist = delta.magnitude;
                if (dist <= CollectRadiusMeters)
                {
                    if (_match.TryCollectArmorPlate(player, BalanceCatalog.ArmorPlatePickupAmount))
                        ForceRecycle();
                    return;
                }

                if (dist <= MagnetRadiusMeters && dist > 0.001f)
                {
                    transform.position += (delta / dist) * (8.5f * dt);
                    magnetized = true;
                }
            }

            if (!magnetized)
            {
                Vector3 pos = transform.position;
                pos.y = _baseY + Mathf.Sin((Time.time - _spawnTime) * 2.6f) * 0.045f;
                transform.position = pos;
            }
        }

        private void EnsureVisual()
        {
            if (transform.childCount > 0)
                return;

            GameObject prefab = _catalog != null ? _catalog.ArmorPlatePickupPrefab : null;
            if (prefab != null)
            {
                var inst = Instantiate(prefab, transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.layer = 2;
                var col = inst.GetComponent<Collider>();
                if (col != null) col.enabled = false;
                return;
            }

            var plate = new GameObject("ArmorPlateMesh");
            plate.layer = 2;
            plate.transform.SetParent(transform, false);
            plate.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            plate.transform.localScale = Vector3.one;

            _ownedFallbackMesh = CoopProductionMeshFactory.BuildSapiArmorPlatePickupMesh();
            var mf = plate.AddComponent<MeshFilter>();
            mf.sharedMesh = _ownedFallbackMesh;

            var mr = plate.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;

            if (_catalog != null)
            {
                _ownedBodyMat = _catalog.CreateRuntimeLitMaterial(new Color(0.12f, 0.16f, 0.22f, 1f), 0.38f);
                _ownedTrimMat = _catalog.CreateRuntimeLitMaterial(
                    new Color(0.16f, 0.58f, 0.86f, 1f),
                    0.48f,
                    new Color(0.14f, 0.56f, 0.88f, 1f) * 0.45f);
                mr.sharedMaterials = new[] { _ownedBodyMat, _ownedTrimMat };
            }
        }

        private static void DestroyOwnedAsset<T>(ref T obj) where T : UnityEngine.Object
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
