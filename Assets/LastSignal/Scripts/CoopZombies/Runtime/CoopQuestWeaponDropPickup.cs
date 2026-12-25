using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Guided Relay Quest completion drop pickup for Wonder Weapon 1 (wpn_arc_disruptor).
    /// Resolves visual prefab exclusively through CoopPolygonThemeCatalog.asset (D-001),
    /// supports Solo (LocalLoopback) and 4P NGO (#if LS_HAS_NGO) idempotent claiming,
    /// and cleans up pooled visual state on disable/despawn.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopQuestWeaponDropPickup : CoopInteractable
    {
        private const string ClaimPrompt = "[E] Claim Arc-Relay Disruptor (Wonder Weapon)";
        private const string RefillPrompt = "[E] Refill Arc-Relay Disruptor Ammo";

        private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color CyanGlowColor = new Color(0.0f, 0.90f, 1.0f, 1.0f);

        private GameObject _visualRoot;
        private Material _ownedFallbackMaterial;
        private Collider _triggerCollider;
        private Light _beaconLight;
        private MaterialPropertyBlock _propBlock;
        private float _bobTime;
        private Vector3 _basePosition;
        private bool _isClaimed;
        private int _claimingSlot;

        public bool IsClaimed => _isClaimed;
        public bool IsClaimPending => _claimingSlot > 0 && !_isClaimed;
        public override InteractPriority Priority => InteractPriority.PowerUpOrb;

        private void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            _triggerCollider = GetComponent<Collider>();
            if (_triggerCollider == null)
            {
                var sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = 1.25f;
                sphere.isTrigger = true;
                _triggerCollider = sphere;
            }
        }

        private void OnDisable()
        {
            _claimingSlot = 0;
            if (_beaconLight != null)
                _beaconLight.enabled = false;
        }

        private void OnDestroy()
        {
            if (_ownedFallbackMaterial != null)
            {
                if (Application.isPlaying) Destroy(_ownedFallbackMaterial);
                else DestroyImmediate(_ownedFallbackMaterial);
                _ownedFallbackMaterial = null;
            }
        }

        public void InitializeDrop(Vector3 worldPos, CoopPolygonThemeCatalog themeCatalog)
        {
            _basePosition = worldPos + Vector3.up * 1.05f;
            transform.position = _basePosition;
            _isClaimed = false;
            _claimingSlot = 0;
            _bobTime = 0f;

            if (_triggerCollider != null)
                _triggerCollider.enabled = true;

            EnsureVisual(themeCatalog);
            if (_visualRoot != null)
                _visualRoot.SetActive(true);
            if (_beaconLight != null)
                _beaconLight.enabled = true;
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        public void MarkClaimed()
        {
            _isClaimed = true;
            _claimingSlot = 0;
            if (_triggerCollider != null)
                _triggerCollider.enabled = false;
            if (_visualRoot != null)
                _visualRoot.SetActive(false);
            if (_beaconLight != null)
                _beaconLight.enabled = false;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void ReleasePendingClaimLockForSlot(int playerSlot)
        {
            if (_claimingSlot == playerSlot)
                _claimingSlot = 0;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return !_isClaimed && player != null && match != null;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (_isClaimed || player == null)
                return string.Empty;

            bool ownsArc = player.Loadout != null && player.Loadout.IsArcDisruptorEquipped;
            return ownsArc ? RefillPrompt : ClaimPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (_isClaimed || match == null || player == null)
                return false;

            int slot = match.LocalPlayerId.Slot;
            if (_claimingSlot > 0 && _claimingSlot != slot)
                return false;

            _claimingSlot = slot;
            bool ok = match.TryClaimQuestArcDisruptor(player, this);
            if (!ok && match.IsRemoteCoopClient)
                return true;

            if (!ok)
                _claimingSlot = 0;
            return ok;
        }

        private void Update()
        {
            if (_isClaimed || _visualRoot == null)
                return;

            _bobTime += Time.deltaTime;
            float bobOffset = Mathf.Sin(_bobTime * 2.4f) * 0.08f;
            _visualRoot.transform.localPosition = new Vector3(0f, bobOffset, 0f);
            _visualRoot.transform.Rotate(0f, 52f * Time.deltaTime, 0f, Space.Self);
        }

        private void EnsureVisual(CoopPolygonThemeCatalog themeCatalog)
        {
            if (_visualRoot != null)
                return;

            GameObject prefab = themeCatalog != null ? themeCatalog.GetArcDisruptorDropPrefab() : null;
            if (prefab != null)
            {
                _visualRoot = Instantiate(prefab, transform);
                _visualRoot.name = "ArcDisruptor_ThemeDropVisual";
                _visualRoot.transform.localPosition = Vector3.zero;
                _visualRoot.transform.localRotation = Quaternion.identity;
                DisableCollidersOnVisual(_visualRoot);
            }
            else
            {
                _visualRoot = new GameObject("ArcDisruptor_ProxyDropVisual");
                _visualRoot.transform.SetParent(transform, false);

                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.name = "Receiver";
                body.transform.SetParent(_visualRoot.transform, false);
                body.transform.localScale = new Vector3(0.14f, 0.16f, 0.72f);
                DestroySafeCollider(body);

                GameObject coil = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coil.name = "ArcCoil";
                coil.transform.SetParent(_visualRoot.transform, false);
                coil.transform.localPosition = new Vector3(0f, 0.04f, 0.28f);
                coil.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                coil.transform.localScale = new Vector3(0.16f, 0.18f, 0.16f);
                DestroySafeCollider(coil);

                if (_ownedFallbackMaterial == null)
                {
                    if (themeCatalog != null)
                        _ownedFallbackMaterial = themeCatalog.CreateRuntimeLitMaterial(CyanGlowColor, 0.45f, CyanGlowColor * 1.8f);
                    else
                    {
                        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                        if (urpLit != null)
                        {
                            _ownedFallbackMaterial = new Material(urpLit);
                            _ownedFallbackMaterial.SetColor(BaseColorShaderId, CyanGlowColor);
                            _ownedFallbackMaterial.EnableKeyword("_EMISSION");
                            _ownedFallbackMaterial.SetColor(EmissionColorShaderId, CyanGlowColor * 1.8f);
                        }
                    }
                }

                if (_ownedFallbackMaterial != null)
                {
                    Renderer[] renderers = _visualRoot.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        renderers[i].sharedMaterial = _ownedFallbackMaterial;
                        renderers[i].GetPropertyBlock(_propBlock);
                        _propBlock.SetColor(BaseColorShaderId, CyanGlowColor);
                        _propBlock.SetColor(EmissionColorShaderId, CyanGlowColor * 1.8f);
                        renderers[i].SetPropertyBlock(_propBlock);
                    }
                }
            }

            if (_beaconLight == null)
            {
                var lightGo = new GameObject("ArcDropBeaconLight");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                _beaconLight = lightGo.AddComponent<Light>();
                _beaconLight.type = LightType.Point;
                _beaconLight.color = CyanGlowColor;
                _beaconLight.range = 4.5f;
                _beaconLight.intensity = 1.6f;
                _beaconLight.shadows = LightShadows.None;
            }
        }

        private static void DisableCollidersOnVisual(GameObject root)
        {
            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
                cols[i].enabled = false;
        }

        private static void DestroySafeCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col == null)
                return;
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
    }
}
