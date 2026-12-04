using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal
{
    /// <summary>Pre-warmed cosmetic shell casing ring buffer with zero-alloc swept raycasts and no physics/AI participation.</summary>
    public sealed class CosmeticCasingPool : MonoBehaviour
    {
        public const int DefaultCapacity = 48;

        private Transform[] shells;
        private Vector3[] velocity;
        private float[] expiry;
        private bool[] active;
        private readonly RaycastHit[] raycastHits = new RaycastHit[4];
        private int next;

        public int Capacity => shells != null ? shells.Length : 0;
        public int ActiveCount { get; private set; }
        public int TotalEjected { get; private set; }
        public int EvictionCount { get; private set; }

        public void Initialize(Material material, int capacity = DefaultCapacity)
        {
            int targetCapacity = Mathf.Max(1, capacity);

            if (shells != null)
            {
                for (int i = 0; i < shells.Length; i++)
                {
                    if (shells[i] != null)
                    {
                        if (Application.isPlaying)
                            Destroy(shells[i].gameObject);
                        else
                            DestroyImmediate(shells[i].gameObject);
                    }
                }
            }

            shells = new Transform[targetCapacity];
            velocity = new Vector3[targetCapacity];
            expiry = new float[targetCapacity];
            active = new bool[targetCapacity];
            next = 0;
            ActiveCount = 0;
            TotalEjected = 0;
            EvictionCount = 0;

            for (int i = 0; i < targetCapacity; i++)
            {
                var shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                shell.name = "Cosmetic brass";
                shell.layer = 2;
                shell.transform.SetParent(transform, false);

                var col = shell.GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                    if (Application.isPlaying)
                        Destroy(col);
                    else
                        DestroyImmediate(col);
                }

                shell.transform.localScale = new Vector3(.008f, .009f, .008f);
                var meshRenderer = shell.GetComponent<Renderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                shells[i] = shell.transform;
                shell.SetActive(false);
            }
        }

        public void Eject(Transform point)
        {
            if (!point || shells == null || shells.Length == 0 || !shells[0])
                return;

            int cap = shells.Length;
            int chosen = -1;

            if (ActiveCount < cap)
            {
                for (int offset = 0; offset < cap; offset++)
                {
                    int idx = (next + offset) % cap;
                    if (!active[idx])
                    {
                        chosen = idx;
                        break;
                    }
                }
            }

            if (chosen >= 0)
            {
                ActiveCount++;
            }
            else
            {
                chosen = next;
                EvictionCount++;
            }

            next = (chosen + 1) % cap;
            TotalEjected++;

            active[chosen] = true;
            shells[chosen].SetPositionAndRotation(point.position, point.rotation);
            velocity[chosen] = point.right * 1.2f + Vector3.up * .65f;
            expiry[chosen] = Time.time + 2.5f;
            shells[chosen].gameObject.SetActive(true);
        }

        private void Update()
        {
            if (shells == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, .05f);
            float now = Time.time;

            for (int i = 0; i < shells.Length; i++)
            {
                if (!active[i] || !shells[i] || !shells[i].gameObject.activeSelf)
                    continue;

                if (now >= expiry[i])
                {
                    shells[i].gameObject.SetActive(false);
                    active[i] = false;
                    if (ActiveCount > 0)
                        ActiveCount--;
                    continue;
                }

                if (velocity[i] == Vector3.zero || dt <= 0f)
                    continue;

                velocity[i] += Physics.gravity * dt;
                Vector3 motion = velocity[i] * dt;
                float distance = motion.magnitude;

                if (distance > 0.0001f)
                {
                    int hitCount = Physics.RaycastNonAlloc(
                        shells[i].position,
                        motion / distance,
                        raycastHits,
                        distance + .005f,
                        1,
                        QueryTriggerInteraction.Ignore);

                    if (hitCount > 0)
                    {
                        int bestIdx = 0;
                        float bestDist = raycastHits[0].distance;
                        for (int h = 1; h < hitCount; h++)
                        {
                            if (raycastHits[h].distance < bestDist)
                            {
                                bestDist = raycastHits[h].distance;
                                bestIdx = h;
                            }
                        }

                        RaycastHit hit = raycastHits[bestIdx];
                        shells[i].position = hit.point + hit.normal * .004f;
                        Vector3 tangent = Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.x) > .9f ? Vector3.forward : Vector3.right).normalized;
                        shells[i].rotation = Quaternion.FromToRotation(shells[i].up, tangent) * shells[i].rotation;
                        velocity[i] = Vector3.zero;
                        continue;
                    }
                }

                shells[i].position += motion;
                shells[i].Rotate(180f * dt, 340f * dt, 0f);
            }
        }

        public void Clear()
        {
            if (shells == null)
                return;

            for (int i = 0; i < shells.Length; i++)
            {
                if (shells[i] != null)
                    shells[i].gameObject.SetActive(false);
                if (active != null)
                    active[i] = false;
                if (velocity != null)
                    velocity[i] = Vector3.zero;
                if (expiry != null)
                    expiry[i] = 0f;
            }

            ActiveCount = 0;
            next = 0;
        }

        private void OnDisable() => Clear();
    }
}
