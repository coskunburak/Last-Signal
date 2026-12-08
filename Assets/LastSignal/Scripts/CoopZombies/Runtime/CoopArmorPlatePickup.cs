using LastSignal.CoopZombies.Domain;
using UnityEngine;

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
        private bool _collected;

        public void Spawn(Vector3 worldPos, CoopZombieMatchController match, CoopPolygonThemeCatalog catalog)
        {
            _match = match;
            _catalog = catalog;
            _remainingSeconds = LifetimeSeconds;
            _collected = false;
            transform.position = new Vector3(worldPos.x, Mathf.Max(0.25f, worldPos.y + 0.35f), worldPos.z);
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

            transform.Rotate(0f, 95f * dt, 0f, Space.Self);

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            if (player == null || player.CurrentArmor >= BalanceCatalog.MaxArmorPoints - 1e-3f)
                return;

            Vector3 delta = player.transform.position - transform.position;
            float dist = delta.magnitude;
            if (dist <= CollectRadiusMeters)
            {
                if (_match.TryCollectArmorPlate(player, BalanceCatalog.ArmorPlatePickupAmount))
                    ForceRecycle();
                return;
            }

            if (dist <= MagnetRadiusMeters && dist > 0.001f)
                transform.position += (delta / dist) * (8.5f * dt);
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

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "ArmorPlateMesh";
            plate.layer = 2;
            plate.transform.SetParent(transform, false);
            plate.transform.localScale = new Vector3(0.38f, 0.44f, 0.08f);
            var c = plate.GetComponent<Collider>();
            if (c != null) Destroy(c);
            if (_catalog != null)
            {
                plate.GetComponent<Renderer>().sharedMaterial = _catalog.CreateRuntimeLitMaterial(
                    new Color(0.18f, 0.62f, 0.88f),
                    0.45f,
                    new Color(0.22f, 0.74f, 0.97f) * 0.6f);
            }
        }
    }
}
