using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// SignalHusk Boss controller (S015 WP-05):
    /// - 1.1s telegraphed 7.0 m/s bull charge with 2.5s wall-slam stun
    /// - 4.5m ground shockwave (35 dmg + 8.5 m/s knockback) with zero-alloc ring VFX
    /// - 3.0x back nodule break stagger &amp; telegraph cancellation
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopSignalHuskBossController : MonoBehaviour
    {
        private static readonly ProfilerMarker BossTickMarker =
            new ProfilerMarker("LastSignal.AI.SignalHuskBoss");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private const int SolidWorldMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const float ShockwaveVisualDuration = 0.40f;

        private readonly RaycastHit[] _castHits = new RaycastHit[8];
        private readonly SignalHuskBossAbility _bossAbility = new SignalHuskBossAbility();

        private CoopZombieAgent _agent;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private CoopPriorityAudioDirector _audioDirector;
        private MaterialPropertyBlock _propBlock;

        private Renderer _noduleRenderer;
        private GameObject _shockwaveRingGo;
        private Renderer _shockwaveRingRenderer;
        private float _shockwaveVisualTimer;
        private int _enemyHitRegionLayer = 8;
        private bool _audioDirectorSearched;
        private bool _initialized;

        public SignalHuskBossAbility BossAbility => _bossAbility;
        public SignalHuskBossPhase Phase => _bossAbility.Phase;
        public bool IsCharging => _bossAbility.IsCharging;
        public bool IsWallSlamStunned => _bossAbility.Phase == SignalHuskBossPhase.WallSlamStunned;
        public bool IsShockwaveVisualActive => _shockwaveVisualTimer > 0f;
        public byte BrokenNoduleCount { get; private set; }

        public int ChargeCount { get; private set; }
        public int WallSlamStunCount { get; private set; }
        public int ShockwaveCount { get; private set; }

        private void Awake()
        {
            RefreshHitRegionLayer();
            ResolveAudioDirector();
        }

        private void OnDisable()
        {
            ResetForDespawn();
        }

        public void BindAndReset(
            CoopZombieAgent agent,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog)
        {
            _agent = agent;
            _match = match;
            _catalog = catalog;

            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            _bossAbility.Reset();
            BrokenNoduleCount = 0;
            ChargeCount = 0;
            WallSlamStunCount = 0;
            ShockwaveCount = 0;
            _shockwaveVisualTimer = 0f;
            _initialized = true;

            RefreshHitRegionLayer();
            if (_audioDirector == null)
                _audioDirectorSearched = false;
            ResolveAudioDirector();
            CacheOrCreateVisuals();
            if (_noduleRenderer != null)
                _noduleRenderer.enabled = true;
            if (_shockwaveRingGo != null)
                _shockwaveRingGo.SetActive(false);
            UpdateNoduleVisual(telegraphing: false);
        }

        public void OnOwnerDied()
        {
            _bossAbility.Reset();
            _shockwaveVisualTimer = 0f;
            if (_shockwaveRingGo != null)
                _shockwaveRingGo.SetActive(false);

            if (_noduleRenderer != null)
            {
                if (_propBlock == null)
                    _propBlock = new MaterialPropertyBlock();
                _noduleRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorId, Color.black);
                _noduleRenderer.SetPropertyBlock(_propBlock);
                _noduleRenderer.enabled = false;
            }
        }

        public void ResetForDespawn()
        {
            if (_agent != null && !_agent.IsDead)
            {
                if (_bossAbility.IsCharging)
                    _agent.SetVaultCoverState(false);
                _agent.SetSpecialTelegraphState(false, transform.position + transform.forward);
            }

            _bossAbility.Reset();
            _shockwaveVisualTimer = 0f;
            if (_shockwaveRingGo != null)
                _shockwaveRingGo.SetActive(false);
            UpdateNoduleVisual(telegraphing: false);
        }

        public void RestoreBrokenNodulesForRespawn(byte brokenCount)
        {
            BrokenNoduleCount = (byte)Mathf.Min(brokenCount, 2);
            UpdateNoduleVisual(telegraphing: false);
        }

        public void OnBossNoduleBroken()
        {
            if (!_initialized)
                return;

            if (BrokenNoduleCount < 2)
                BrokenNoduleCount++;

            _bossAbility.NotifyBossNoduleBroken();
            _agent?.SetSpecialTelegraphState(false, transform.position + transform.forward);
            _agent?.ForceStagger(BalanceCatalog.BossNoduleStaggerSeconds);
            UpdateNoduleVisual(telegraphing: false);
        }

        public void OnHeadshotInterrupt()
        {
            _bossAbility.OnHeadshotInterrupt();
        }

        public bool TickTimeSliced(in ZombieContext ctx, float sliceDt, Transform targetPlayer, bool hasValidTarget, out bool holdsStandardMovement)
        {
            holdsStandardMovement = false;
            if (!_initialized || _agent == null || _agent.IsDead || _agent.Archetype != ZombieArchetype.SignalHusk)
                return false;

            using (BossTickMarker.Auto())
            {
                if (_bossAbility.Phase != SignalHuskBossPhase.Chasing)
                {
                    holdsStandardMovement = true;
                    return true;
                }

                if (!hasValidTarget || targetPlayer == null || !ctx.HasEnteredInterior)
                    return false;

                if (_bossAbility.CanTriggerShockwave(in ctx) && _bossAbility.BeginShockwaveWindup())
                {
                    _agent.SetSpecialTelegraphState(true, targetPlayer.position);
                    EmitBossRoar("[SIGNAL HUSK SHOCKWAVE]");
                    UpdateNoduleVisual(telegraphing: true);
                    holdsStandardMovement = true;
                    return true;
                }

                bool hasLos = HasClearLineOfSight(targetPlayer.position + Vector3.up * 1.4f);
                var chargeCtx = new ZombieContext(
                    ctx.EntityId,
                    ctx.Archetype,
                    ctx.SelfPosition,
                    ctx.TargetPosition,
                    ctx.DistanceToTarget,
                    hasLineOfSight: hasLos,
                    isAlive: ctx.IsAlive,
                    isCrawler: ctx.IsCrawler,
                    isStaggered: ctx.IsStaggered,
                    hasEnteredInterior: ctx.HasEnteredInterior,
                    currentWave: ctx.CurrentWave,
                    isBlackoutWave: ctx.IsBlackoutWave);

                if (_bossAbility.CanTriggerCharge(in chargeCtx))
                {
                    Vector3 dir = targetPlayer.position - transform.position;
                    dir.y = 0f;
                    Vec3 chargeDir = dir.sqrMagnitude > 0.001f
                        ? new Vec3(dir.x, 0f, dir.z).Normalized()
                        : new Vec3(transform.forward.x, 0f, transform.forward.z).Normalized();

                    if (_bossAbility.BeginChargeTelegraph(chargeDir))
                    {
                        _agent.SetSpecialTelegraphState(true, targetPlayer.position);
                        EmitBossRoar("[SIGNAL HUSK CHARGE]");
                        UpdateNoduleVisual(telegraphing: true);
                        holdsStandardMovement = true;
                        return true;
                    }
                }

                return false;
            }
        }

        public void TickFrameUpdate(float dt)
        {
            if (!_initialized || _agent == null || _agent.IsDead || dt <= 0f)
                return;

            TickShockwaveRingVisual(dt);

            SignalHuskBossPhase prevPhase = _bossAbility.Phase;
            _bossAbility.ExecuteAbility(dt);

            if (_bossAbility.JustStartedChargeThisTick)
            {
                ChargeCount++;
                _agent.SetSpecialTelegraphState(false, transform.position + new Vector3(_bossAbility.ChargeDirection.X, 0f, _bossAbility.ChargeDirection.Z));
                _agent.SetVaultCoverState(true); // Detach NavMeshAgent cleanly during ballistic bull charge
            }

            if (_bossAbility.JustTriggeredShockwaveThisTick)
            {
                ExecuteGroundShockwave();
            }

            if (_bossAbility.Phase == SignalHuskBossPhase.Charging)
            {
                StepChargeMovement(dt);
                UpdateNoduleVisual(telegraphing: true);
            }
            else if (prevPhase == SignalHuskBossPhase.Charging && _bossAbility.Phase == SignalHuskBossPhase.Chasing)
            {
                _agent.SetVaultCoverState(false);
                UpdateNoduleVisual(telegraphing: false);
            }
            else if (_bossAbility.Phase == SignalHuskBossPhase.ChargeTelegraph ||
                     _bossAbility.Phase == SignalHuskBossPhase.ShockwaveWindup)
            {
                UpdateNoduleVisual(telegraphing: true);
            }
            else
            {
                UpdateNoduleVisual(telegraphing: false);
            }
        }

        private void StepChargeMovement(float dt)
        {
            Vec3 d = _bossAbility.ChargeDirection;
            Vector3 dir = new Vector3(d.X, 0f, d.Z);
            if (dir.sqrMagnitude < 0.001f)
                dir = transform.forward;
            dir.Normalize();

            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            float stepDist = BalanceCatalog.SignalHuskChargeSpeedMps * dt;
            Vector3 castOrigin = transform.position + Vector3.up * 0.95f;
            int hits = Physics.SphereCastNonAlloc(castOrigin, 0.45f, dir, _castHits, stepDist + 0.55f, SolidWorldMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                Collider col = _castHits[i].collider;
                if (!IsSolidWorldObstacle(col))
                    continue;

                _bossAbility.NotifyWallCollision();
                WallSlamStunCount++;
                _agent.SetVaultCoverState(false);
                _agent.ForceStagger(BalanceCatalog.SignalHuskWallSlamStunSeconds);
                PlayWallSlamCue();
                UpdateNoduleVisual(telegraphing: false);
                return;
            }

            transform.position += dir * stepDist;

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            if (player != null)
            {
                Vector3 delta = player.transform.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= 1.65f * 1.65f)
                {
                    _bossAbility.NotifyChargeHitPlayer();
                    _agent.SetVaultCoverState(false);
                    int targetSlot = _agent != null ? _agent.TargetPlayerSlot : 0;
                    if (_match.TryAcquireZombieAttackToken(targetSlot, Time.time))
                    {
                        _match.NotifyPlayerDamaged(_agent.ContactDamage, transform.position, ZombieArchetype.SignalHusk);
                        _agent?.ResetMeleeAttackCooldown();
                    }
                    player.ApplyExternalKnockback(dir * 7.5f);
                    UpdateNoduleVisual(telegraphing: false);
                }
            }
        }

        private void ExecuteGroundShockwave()
        {
            ShockwaveCount++;
            _agent.SetSpecialTelegraphState(false, transform.position + transform.forward);
            UpdateNoduleVisual(telegraphing: false);

            _shockwaveVisualTimer = ShockwaveVisualDuration;
            if (_shockwaveRingGo != null)
            {
                _shockwaveRingGo.SetActive(true);
                _shockwaveRingGo.transform.localScale = new Vector3(0.5f, 0.04f, 0.5f);
            }

            PlayShockwaveImpactCue();

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            if (player != null)
            {
                Vec3 bossVec = new Vec3(transform.position.x, transform.position.y, transform.position.z);
                Vec3 playerVec = new Vec3(player.transform.position.x, player.transform.position.y, player.transform.position.z);
                if (SignalHuskBossAbility.IsWithinShockwaveRadius(bossVec, playerVec))
                {
                    int targetSlot = _agent != null ? _agent.TargetPlayerSlot : 0;
                    if (_match.TryAcquireZombieAttackToken(targetSlot, Time.time))
                    {
                        _match.NotifyPlayerDamaged(BalanceCatalog.SignalHuskShockwaveDamage, transform.position, ZombieArchetype.SignalHusk);
                        _agent?.ResetMeleeAttackCooldown();
                    }
                    Vector3 pushDir = player.transform.position - transform.position;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 0.001f)
                        pushDir = transform.forward;
                    player.ApplyExternalKnockback(pushDir.normalized * BalanceCatalog.SignalHuskShockwaveKnockbackMps);
                }
            }
        }

        private void TickShockwaveRingVisual(float dt)
        {
            if (_shockwaveVisualTimer <= 0f || _shockwaveRingGo == null)
                return;

            _shockwaveVisualTimer = Mathf.Max(0f, _shockwaveVisualTimer - dt);
            float t = 1f - (_shockwaveVisualTimer / ShockwaveVisualDuration);
            float radius = Mathf.Lerp(0.6f, BalanceCatalog.SignalHuskShockwaveRadiusMeters * 2.0f, t);
            _shockwaveRingGo.transform.localScale = new Vector3(radius, 0.03f, radius);

            if (_shockwaveRingRenderer != null)
            {
                float alpha = Mathf.Clamp01(1f - t);
                _shockwaveRingRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, new Color(0.96f, 0.24f, 0.48f, alpha * 0.65f));
                _shockwaveRingRenderer.SetPropertyBlock(_propBlock);
            }

            if (_shockwaveVisualTimer <= 0f)
                _shockwaveRingGo.SetActive(false);
        }

        private bool HasClearLineOfSight(Vector3 targetHeadPos)
        {
            Vector3 origin = _agent != null ? _agent.HeadWorldCenter : transform.position + Vector3.up * 1.6f;
            Vector3 delta = targetHeadPos - origin;
            float dist = delta.magnitude;
            if (dist <= 0.1f)
                return true;

            int hits = Physics.RaycastNonAlloc(origin, delta / dist, _castHits, dist, SolidWorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (IsSolidWorldObstacle(_castHits[i].collider))
                    return false;
            }
            return true;
        }

        private bool IsSolidWorldObstacle(Collider col)
        {
            if (col == null || col.isTrigger)
                return false;
            int layer = col.gameObject.layer;
            if (layer == 2 || layer == _enemyHitRegionLayer || layer == CoopWeaponViewModelRig.ViewModelLayer)
                return false;
            Transform root = col.transform.root;
            if (root == transform.root)
                return false;
            if (_match != null && _match.LocalPlayer != null && root == _match.LocalPlayer.transform.root)
                return false;
            if (col.GetComponent<CoopZombieHitbox>() != null || col.GetComponentInParent<CoopZombieAgent>() != null)
                return false;
            return true;
        }

        private void EmitBossRoar(string subtitleTag)
        {
            ResolveAudioDirector();
            if (_audioDirector != null && _audioDirector.Catalog != null)
                _audioDirector.PlayThreatCue(_audioDirector.Catalog.SignalHuskRoarClips, transform.position);

            _match?.EmitDirectionalThreatSubtitle(subtitleTag, transform.position);
            CoopTacticalFlashlightController.NotifyGlobalFault(FlashlightFaultKind.BossRoarSurge);
        }

        private void PlayWallSlamCue()
        {
            ResolveAudioDirector();
            if (_audioDirector != null && _audioDirector.Catalog != null)
                _audioDirector.PlayZombieAudio(_audioDirector.Catalog.MeleeImpactClips, transform.position, AudioPriorityTier.CombatFeedback);
        }

        private void PlayShockwaveImpactCue()
        {
            ResolveAudioDirector();
            if (_audioDirector != null && _audioDirector.Catalog != null)
                _audioDirector.PlayThreatCue(_audioDirector.Catalog.SignalHuskRoarClips, transform.position);
        }

        private void RefreshHitRegionLayer()
        {
            int hitLayer = LayerMask.NameToLayer("EnemyHitRegion");
            _enemyHitRegionLayer = hitLayer >= 0 ? hitLayer : 8;
        }

        private void ResolveAudioDirector()
        {
            if (_audioDirector != null || _audioDirectorSearched)
                return;

            if (_match != null && _match.LocalPlayer != null)
                _audioDirector = _match.LocalPlayer.GetComponent<CoopPriorityAudioDirector>()
                    ?? _match.LocalPlayer.GetComponentInChildren<CoopPriorityAudioDirector>();

            if (_audioDirector == null && _match != null)
                _audioDirector = _match.GetComponent<CoopPriorityAudioDirector>()
                    ?? _match.GetComponentInChildren<CoopPriorityAudioDirector>();

            if (_audioDirector == null)
                _audioDirector = FindAnyObjectByType<CoopPriorityAudioDirector>();

            _audioDirectorSearched = true;
        }

        private void CacheOrCreateVisuals()
        {
            if (_noduleRenderer == null)
            {
                Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    Renderer r = allRenderers[i];
                    if (r != null && string.Equals(r.gameObject.name, "BossNoduleGlow", System.StringComparison.OrdinalIgnoreCase))
                    {
                        _noduleRenderer = r;
                        break;
                    }
                }

                if (_noduleRenderer == null)
                {
                    Transform nodule = transform.Find("Hitbox_BossNodule");
                    if (nodule != null)
                        _noduleRenderer = nodule.GetComponentInChildren<Renderer>(true);
                }
            }

            if (_shockwaveRingGo == null)
            {
                Transform existingRing = transform.Find("SignalHuskShockwaveRing");
                if (existingRing != null)
                {
                    _shockwaveRingGo = existingRing.gameObject;
                    _shockwaveRingRenderer = _shockwaveRingGo.GetComponent<Renderer>();
                }
                else
                {
                    _shockwaveRingGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    _shockwaveRingGo.name = "SignalHuskShockwaveRing";
                    _shockwaveRingGo.layer = 2;
                    Collider col = _shockwaveRingGo.GetComponent<Collider>();
                    if (col != null)
                        Destroy(col);
                    _shockwaveRingGo.transform.SetParent(transform, false);
                    _shockwaveRingGo.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                    _shockwaveRingGo.transform.localScale = new Vector3(1f, 0.03f, 1f);
                    _shockwaveRingRenderer = _shockwaveRingGo.GetComponent<Renderer>();
                    if (_shockwaveRingRenderer != null)
                    {
                        _shockwaveRingRenderer.shadowCastingMode = ShadowCastingMode.Off;
                        if (_catalog != null)
                            _shockwaveRingRenderer.sharedMaterial = _catalog.CreateRuntimeUnlitMaterial(new Color(0.95f, 0.22f, 0.45f, 0.65f));
                    }
                    _shockwaveRingGo.SetActive(false);
                }
            }
        }

        private void UpdateNoduleVisual(bool telegraphing)
        {
            if (_noduleRenderer == null)
                return;

            _noduleRenderer.GetPropertyBlock(_propBlock);
            if (BrokenNoduleCount >= 2)
            {
                _propBlock.SetColor(EmissionColorId, new Color(0.22f, 0.04f, 0.08f, 1f));
            }
            else
            {
                float scale = BrokenNoduleCount == 1
                    ? (telegraphing ? 1.5f : 0.55f)
                    : (telegraphing ? 2.6f : 1.0f);
                _propBlock.SetColor(EmissionColorId, new Color(1.35f * scale, 0.20f * scale, 0.55f * scale, 1f));
            }
            _noduleRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
