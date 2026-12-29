using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    /// <summary>
    /// Compact 5-byte NGO 2.x INetworkSerializable payload (2-byte ushort DismembermentMask + 3-byte quantized direction).
    /// </summary>
    public struct DismembermentNetPayload : INetworkSerializable, IEquatable<DismembermentNetPayload>
    {
        public const int WireSizeBytes = DismembermentNetSnapshot.WireSizeBytes; // 5 bytes

        public ushort Mask;
        public sbyte DirX;
        public sbyte DirY;
        public sbyte DirZ;

        public static DismembermentNetPayload FromDomain(in DismembermentNetSnapshot snapshot)
        {
            return new DismembermentNetPayload
            {
                Mask = snapshot.Mask,
                DirX = snapshot.DirX,
                DirY = snapshot.DirY,
                DirZ = snapshot.DirZ
            };
        }

        public DismembermentNetSnapshot ToDomain()
        {
            return new DismembermentNetSnapshot(Mask, DirX, DirY, DirZ);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Mask);
            serializer.SerializeValue(ref DirX);
            serializer.SerializeValue(ref DirY);
            serializer.SerializeValue(ref DirZ);
        }

        public bool Equals(DismembermentNetPayload other)
        {
            return Mask == other.Mask
                && DirX == other.DirX
                && DirY == other.DirY
                && DirZ == other.DirZ;
        }

        public override bool Equals(object obj) => obj is DismembermentNetPayload other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Mask.GetHashCode();
                hash = (hash * 397) ^ DirX.GetHashCode();
                hash = (hash * 397) ^ DirY.GetHashCode();
                hash = (hash * 397) ^ DirZ.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>
    /// Compact 6-byte NGO 2.x INetworkSerializable payload for S-GORE-04 explosive gore replication.
    /// </summary>
    public struct Bo6ExplosiveGoreNetMessage : INetworkSerializable, IEquatable<Bo6ExplosiveGoreNetMessage>
    {
        public const int WireSizeBytes = Bo6ExplosiveGoreNetPayload.WireSizeBytes; // 6 bytes

        public byte FeedbackType;
        public byte StruckZone;
        public byte CaliberSpeedDeciMps;
        public sbyte DirX;
        public sbyte DirY;
        public sbyte DirZ;

        public static Bo6ExplosiveGoreNetMessage FromDomain(in Bo6ExplosiveGoreNetPayload payload)
        {
            return new Bo6ExplosiveGoreNetMessage
            {
                FeedbackType = payload.FeedbackType,
                StruckZone = payload.StruckZone,
                CaliberSpeedDeciMps = payload.CaliberSpeedDeciMps,
                DirX = payload.DirX,
                DirY = payload.DirY,
                DirZ = payload.DirZ
            };
        }

        public Bo6ExplosiveGoreNetPayload ToDomain()
        {
            return new Bo6ExplosiveGoreNetPayload(FeedbackType, StruckZone, CaliberSpeedDeciMps, DirX, DirY, DirZ);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref FeedbackType);
            serializer.SerializeValue(ref StruckZone);
            serializer.SerializeValue(ref CaliberSpeedDeciMps);
            serializer.SerializeValue(ref DirX);
            serializer.SerializeValue(ref DirY);
            serializer.SerializeValue(ref DirZ);
        }

        public bool Equals(Bo6ExplosiveGoreNetMessage other)
        {
            return FeedbackType == other.FeedbackType
                && StruckZone == other.StruckZone
                && CaliberSpeedDeciMps == other.CaliberSpeedDeciMps
                && DirX == other.DirX
                && DirY == other.DirY
                && DirZ == other.DirZ;
        }

        public override bool Equals(object obj) => obj is Bo6ExplosiveGoreNetMessage other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = FeedbackType.GetHashCode();
                hash = (hash * 397) ^ StruckZone.GetHashCode();
                hash = (hash * 397) ^ CaliberSpeedDeciMps.GetHashCode();
                hash = (hash * 397) ^ DirX.GetHashCode();
                hash = (hash * 397) ^ DirY.GetHashCode();
                hash = (hash * 397) ^ DirZ.GetHashCode();
                return hash;
            }
        }
    }
#endif

    /// <summary>
    /// S-GORE-02 WP-04: 4P Co-op 5-byte dismemberment replication (ushort DismembermentMask + 3 sbytes impulse dir)
    /// under #if LS_HAS_NGO, with full Solo (LocalLoopback) parity and 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
#if LS_HAS_NGO
    public sealed class CoopDismembermentNetSync : NetworkBehaviour
#else
    public sealed class CoopDismembermentNetSync : MonoBehaviour
#endif
    {
        private CoopOrganicDismembermentController _dismembermentController;
        private CoopZombieCrawlerTransition _crawlerTransition;
        private CoopRegionalRagdollController _ragdollController;

#if LS_HAS_NGO
        private readonly NetworkVariable<DismembermentNetPayload> _netState =
            new NetworkVariable<DismembermentNetPayload>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<Bo6ExplosiveGoreNetMessage> _explosiveGoreState =
            new NetworkVariable<Bo6ExplosiveGoreNetMessage>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);
        private bool _isNetSubscribed;
#endif

        private DismembermentNetSnapshot _lastPublishedSnapshot;
        private DismembermentMask _appliedRemoteMask;
        private CoopZombieEyeGlowController _eyeGlowController;
        private bool _initialized;

        public DismembermentNetSnapshot LastPublishedSnapshot => _lastPublishedSnapshot;
        public Bo6ExplosiveGoreNetPayload LastExplosiveGorePayload { get; private set; }
        public DismembermentMask AppliedRemoteMask => _appliedRemoteMask;
        public int TotalBytesPublished { get; private set; }
        public int TotalPayloadsApplied { get; private set; }
        public int TotalExplosiveGoreBytesPublished { get; private set; }
        public int TotalExplosiveGorePayloadsApplied { get; private set; }
        public CoopRegionalRagdollController RagdollController => _ragdollController;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _dismembermentController = GetComponent<CoopOrganicDismembermentController>();
            _crawlerTransition = GetComponent<CoopZombieCrawlerTransition>();
            _ragdollController = GetComponent<CoopRegionalRagdollController>();
            _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
            _initialized = true;
        }

        public void BindForTesting(
            CoopOrganicDismembermentController dismembermentController,
            CoopZombieCrawlerTransition crawlerTransition = null,
            CoopRegionalRagdollController ragdollController = null)
        {
            _dismembermentController = dismembermentController;
            _crawlerTransition = crawlerTransition;
            _ragdollController = ragdollController;
            _initialized = true;
        }

        public bool PublishState(DismembermentMask fullMask, Vector3 impulseDirWorld)
        {
            EnsureInitialized();

            var dir = new Float3(impulseDirWorld.x, impulseDirWorld.y, impulseDirWorld.z);
            DismembermentNetSnapshot snapshot = DismembermentNetSnapshot.Pack(fullMask, dir);
            if (snapshot.Equals(_lastPublishedSnapshot) && fullMask != DismembermentMask.None)
                return false;

            _lastPublishedSnapshot = snapshot;
            if (fullMask != DismembermentMask.None)
                TotalBytesPublished += DismembermentNetSnapshot.WireSizeBytes;

#if LS_HAS_NGO
            if (IsSpawned && IsServer)
                _netState.Value = DismembermentNetPayload.FromDomain(in snapshot);
#endif
            return true;
        }

        public void ApplyRemoteSnapshot(in DismembermentNetSnapshot snapshot, LimbZone hintZone = LimbZone.Head)
        {
            EnsureInitialized();

            DismembermentMask targetMask = (DismembermentMask)snapshot.Mask;
            Float3 unpackedDir = snapshot.UnpackDirection();
            var impulseDirWorld = new Vector3(unpackedDir.X, unpackedDir.Y, unpackedDir.Z);

            if (targetMask == DismembermentMask.None)
                return;

            if (_dismembermentController != null)
            {
                DismembermentMask newlySevered = _dismembermentController.ApplyRemoteDismembermentMask(targetMask, hintZone);
                if (newlySevered != DismembermentMask.None)
                {
                    _dismembermentController.TriggerGore03Audiovisuals(
                        newlySevered,
                        hintZone,
                        _dismembermentController.transform.position + Vector3.up * 1.4f,
                        impulseDirWorld,
                        caliberEnergy: 40.0f,
                        isLocalShooter: false,
                        localViewModel: null);
                }
            }

            _crawlerTransition?.ApplyRemoteState(targetMask, impulseDirWorld);

            _appliedRemoteMask |= targetMask;
            TotalPayloadsApplied++;
        }

        public bool PublishExplosiveGore(
            KillFeedbackType feedbackType,
            LimbZone struckZone,
            float caliberBaseSpeedMps,
            Vector3 bulletDirWorld)
        {
            EnsureInitialized();

            var dirDomain = new Float3(bulletDirWorld.x, bulletDirWorld.y, bulletDirWorld.z);
            Bo6ExplosiveGoreNetPayload payload = Bo6ExplosiveGoreNetPayload.Pack(
                feedbackType,
                struckZone,
                caliberBaseSpeedMps,
                dirDomain);

            LastExplosiveGorePayload = payload;
            TotalExplosiveGoreBytesPublished += Bo6ExplosiveGoreNetPayload.WireSizeBytes;

#if LS_HAS_NGO
            if (IsSpawned && IsServer)
                _explosiveGoreState.Value = Bo6ExplosiveGoreNetMessage.FromDomain(in payload);
#endif
            return true;
        }

        public void ApplyRemoteExplosiveGore(in Bo6ExplosiveGoreNetPayload payload)
        {
            EnsureInitialized();

            KillFeedbackType feedbackType = payload.FeedbackType <= (byte)KillFeedbackType.ExplosiveOverkill
                ? (KillFeedbackType)payload.FeedbackType
                : KillFeedbackType.StandardKill;
            LimbZone zone = payload.StruckZone <= (byte)LimbZone.Torso
                ? (LimbZone)payload.StruckZone
                : LimbZone.Head;

            Float3 unpackedDir = payload.UnpackDirection();
            var dirWorld = new Vector3(unpackedDir.X, unpackedDir.Y, unpackedDir.Z);
            float caliberSpeedMps = payload.UnpackCaliberSpeedMps();

            Transform stumpTr = _dismembermentController != null
                ? _dismembermentController.GetAttachedStumpTransform(zone)
                : null;
            Vector3 impactPos = stumpTr != null
                ? stumpTr.position
                : transform.position + Vector3.up * 1.4f;

            CoopExplosiveGoreOrchestrator.EnsureInstance().ExecuteExplosiveKill(
                feedbackType,
                zone,
                impactPos,
                transform.position,
                dirWorld,
                weaponId: null,
                isLocalKiller: false,
                stumpTransform: stumpTr,
                ragdollController: _ragdollController,
                eyeGlowController: _eyeGlowController,
                localViewModel: null,
                cameraDynamics: null,
                fallbackCamera: null,
                hitmarkerHud: null,
                scorePoints: 0,
                distanceMeters: 4.0f,
                caliberBaseSpeedOverride: caliberSpeedMps);

            if (_ragdollController != null)
            {
                _ragdollController.EnsureInitialized();
                if (_ragdollController.HasRagdollBodies)
                {
                    Vector3 safeDir = dirWorld.sqrMagnitude > 0.0001f ? dirWorld.normalized : Vector3.up;
                    DismembermentMask mask = _dismembermentController != null ? _dismembermentController.CurrentMask : _appliedRemoteMask;
                    if (feedbackType == KillFeedbackType.ExplosiveOverkill)
                    {
                        float launchSpeed = Mathf.Clamp(caliberSpeedMps, 6.0f, ExplosivePhysicsDomain.MaxSafeLaunchSpeedMps);
                        Vector3 launchVel = safeDir * launchSpeed;
                        Vector3 spinDeg = new Vector3(launchVel.z * 52f, 260f, -launchVel.x * 52f);
                        _ragdollController.ActivateExplosiveBlastRagdoll(zone, mask, transform.position - safeDir, launchVel, spinDeg);
                    }
                    else
                    {
                        float horizSpeed = Mathf.Clamp(caliberSpeedMps * 0.85f, 2.4f, 8.8f);
                        float lift = Mathf.Clamp((caliberSpeedMps - 5.0f) * 0.65f, 0.55f, 3.6f);
                        Vector3 wholeBodyVel = new Vector3(safeDir.x * horizSpeed, lift, safeDir.z * horizSpeed);
                        Vector3 extraVel = safeDir * (horizSpeed * 0.48f) + Vector3.up * 0.7f;
                        Vector3 spinDeg = new Vector3(-safeDir.z * 260f, 180f, safeDir.x * 260f);
                        _ragdollController.ActivateWeaponKillRagdoll(
                            zone,
                            mask,
                            impactPos,
                            wholeBodyVel,
                            extraVel,
                            spinDeg,
                            Mathf.Clamp(caliberSpeedMps * 1.45f, 9.5f, 13.5f),
                            4.2f);
                    }
                }
            }

            LastExplosiveGorePayload = payload;
            TotalExplosiveGorePayloadsApplied++;
        }

        public void ResetForPool()
        {
            _lastPublishedSnapshot = default;
            LastExplosiveGorePayload = default;
            _appliedRemoteMask = DismembermentMask.None;

#if LS_HAS_NGO
            if (IsSpawned && IsServer)
            {
                _netState.Value = default;
                _explosiveGoreState.Value = default;
            }
#endif
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EnsureInitialized();

            if (!_isNetSubscribed)
            {
                _netState.OnValueChanged += HandleNetStateChanged;
                _explosiveGoreState.OnValueChanged += HandleExplosiveGoreStateChanged;
                _isNetSubscribed = true;
            }

            if (!IsServer)
            {
                DismembermentNetSnapshot snap = _netState.Value.ToDomain();
                if (snap.Mask != 0)
                    ApplyRemoteSnapshot(in snap);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_isNetSubscribed)
            {
                _netState.OnValueChanged -= HandleNetStateChanged;
                _explosiveGoreState.OnValueChanged -= HandleExplosiveGoreStateChanged;
                _isNetSubscribed = false;
            }

            base.OnNetworkDespawn();
        }

        private void HandleNetStateChanged(DismembermentNetPayload previous, DismembermentNetPayload current)
        {
            if (IsServer)
                return;

            DismembermentNetSnapshot snap = current.ToDomain();
            if (snap.Mask == 0)
                return;

            ApplyRemoteSnapshot(in snap);
        }

        private void HandleExplosiveGoreStateChanged(Bo6ExplosiveGoreNetMessage previous, Bo6ExplosiveGoreNetMessage current)
        {
            if (IsServer)
                return;

            Bo6ExplosiveGoreNetPayload payload = current.ToDomain();
            if (payload.CaliberSpeedDeciMps == 0)
                return;

            ApplyRemoteExplosiveGore(in payload);
        }
#endif
    }
}
