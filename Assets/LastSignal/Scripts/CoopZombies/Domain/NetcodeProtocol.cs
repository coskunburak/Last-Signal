using System;
using System.Collections.Generic;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum ZombieAnimState : byte
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Attack = 3,
        Stagger = 4,
        Crawl = 5,
        Dead = 6,
        TearBarricade = 7,
        SpecialTelegraph = 8,
        KickAttack = 9,
        Turn = 10
    }

    /// <summary>
    /// Canonical dismemberment bitmask constants and helpers replicated in the 12B zombie snapshot (S014).
    /// </summary>
    public static class DismemberFlags
    {
        public const byte None = 0;
        public const byte Head = 1 << 0;
        public const byte LArm = 1 << 1;
        public const byte RArm = 1 << 2;
        public const byte LLeg = 1 << 3;
        public const byte RLeg = 1 << 4;
        public const byte AllArms = LArm | RArm;
        public const byte AllLegs = LLeg | RLeg;
        public const byte ValidMask = Head | LArm | RArm | LLeg | RLeg;

        public static bool HasFlag(byte mask, byte flag)
        {
            return flag != None && (mask & flag) == flag;
        }

        public static bool HasHead(byte mask)
        {
            return (mask & Head) != 0;
        }

        public static bool HasAnyArm(byte mask)
        {
            return (mask & AllArms) != 0;
        }

        public static bool HasBothArms(byte mask)
        {
            return (mask & AllArms) == AllArms;
        }

        public static bool HasAnyLeg(byte mask)
        {
            return (mask & AllLegs) != 0;
        }

        public static byte FromHitZone(HitZoneKind zone)
        {
            switch (zone)
            {
                case HitZoneKind.Head: return Head;
                case HitZoneKind.LeftArm: return LArm;
                case HitZoneKind.RightArm: return RArm;
                case HitZoneKind.LeftLeg: return LLeg;
                case HitZoneKind.RightLeg: return RLeg;
                default: return None;
            }
        }

        public static int CountSeveredLimbs(byte mask)
        {
            int count = 0;
            byte masked = (byte)(mask & ValidMask);
            while (masked != 0)
            {
                count += masked & 1;
                masked >>= 1;
            }
            return count;
        }
    }

    public readonly struct ZombieReplicationState
    {
        public int EntityId { get; }
        public ZombieArchetype Archetype { get; }
        public float PosX { get; }
        public float PosY { get; }
        public float PosZ { get; }
        public float YawDeg { get; }
        public ZombieAnimState AnimState { get; }
        public byte DismemberMask { get; }
        public byte HealthRatioByte { get; }

        public ZombieReplicationState(
            int entityId,
            ZombieArchetype archetype,
            float posX,
            float posY,
            float posZ,
            float yawDeg,
            ZombieAnimState animState,
            byte dismemberMask,
            byte healthRatioByte)
        {
            EntityId = entityId;
            Archetype = archetype;
            PosX = posX;
            PosY = posY;
            PosZ = posZ;
            YawDeg = yawDeg;
            AnimState = animState;
            DismemberMask = dismemberMask;
            HealthRatioByte = healthRatioByte;
        }

        public ZombieSnapshotEntry ToEntry()
        {
            ZombieReplicationState self = this;
            return ZombieSnapshotEntry.FromReplicationState(in self);
        }
    }

    public readonly struct ZombieSnapshotEntry : IEquatable<ZombieSnapshotEntry>
    {
        public int EntityId { get; }
        public ushort NetworkEntityId => (ushort)(EntityId & 0xFFFF);
        public ZombieArchetype Archetype { get; }
        public Vec3 Position { get; }
        public float PosX => Position.X;
        public float PosY => Position.Y;
        public float PosZ => Position.Z;
        public float YawDeg { get; }
        public ZombieAnimState AnimState { get; }
        public byte DismemberMask { get; }
        public byte HealthRatioByte { get; }

        public float HealthRatio01 => HealthRatioByte / 255f;
        public bool IsDead => AnimState == ZombieAnimState.Dead || HealthRatioByte == 0;
        public bool CanConvertToCrawler => Archetype != ZombieArchetype.SignalHusk;
        public bool IsCrawler => !IsDead && (AnimState == ZombieAnimState.Crawl || (CanConvertToCrawler && DismemberFlags.HasAnyLeg(DismemberMask)));
        public bool IsHeadPopped => DismemberFlags.HasHead(DismemberMask);
        public bool IsSpecialTelegraph => !IsDead && AnimState == ZombieAnimState.SpecialTelegraph;
        public bool HasAnyArmSevered => DismemberFlags.HasAnyArm(DismemberMask);
        public bool HasBothArmsSevered => DismemberFlags.HasBothArms(DismemberMask);
        public bool HasAnyLegSevered => DismemberFlags.HasAnyLeg(DismemberMask);

        public ZombieSnapshotEntry(
            int entityId,
            ZombieArchetype archetype,
            Vec3 position,
            float yawDeg,
            ZombieAnimState animState,
            byte dismemberMask,
            byte healthRatioByte)
        {
            EntityId = entityId & 0xFFFF;
            Archetype = SanitizeArchetype(archetype);
            Position = new Vec3(
                PlayerSnapshotEntry.SanitizeFinite(position.X),
                PlayerSnapshotEntry.SanitizeFinite(position.Y),
                PlayerSnapshotEntry.SanitizeFinite(position.Z));
            YawDeg = PlayerSnapshotEntry.WrapYawDeg(yawDeg);
            AnimState = SanitizeAnimState(animState);
            DismemberMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            HealthRatioByte = healthRatioByte;
        }

        public static ZombieSnapshotEntry FromReplicationState(in ZombieReplicationState state)
        {
            return new ZombieSnapshotEntry(
                state.EntityId,
                state.Archetype,
                new Vec3(state.PosX, state.PosY, state.PosZ),
                state.YawDeg,
                state.AnimState,
                state.DismemberMask,
                state.HealthRatioByte);
        }

        public ZombieReplicationState ToReplicationState()
        {
            return new ZombieReplicationState(
                EntityId,
                Archetype,
                Position.X,
                Position.Y,
                Position.Z,
                YawDeg,
                AnimState,
                DismemberMask,
                HealthRatioByte);
        }

        public bool Equals(ZombieSnapshotEntry other)
        {
            return EntityId == other.EntityId
                && Archetype == other.Archetype
                && Position.Equals(other.Position)
                && YawDeg.Equals(other.YawDeg)
                && AnimState == other.AnimState
                && DismemberMask == other.DismemberMask
                && HealthRatioByte == other.HealthRatioByte;
        }

        public override bool Equals(object obj) => obj is ZombieSnapshotEntry other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = EntityId;
                hash = (hash * 397) ^ ((int)Archetype);
                hash = (hash * 397) ^ Position.GetHashCode();
                hash = (hash * 397) ^ YawDeg.GetHashCode();
                hash = (hash * 397) ^ ((int)AnimState);
                hash = (hash * 397) ^ DismemberMask;
                hash = (hash * 397) ^ HealthRatioByte;
                return hash;
            }
        }

        public static bool operator ==(ZombieSnapshotEntry left, ZombieSnapshotEntry right) => left.Equals(right);
        public static bool operator !=(ZombieSnapshotEntry left, ZombieSnapshotEntry right) => !left.Equals(right);

        public static ZombieArchetype SanitizeArchetype(ZombieArchetype archetype)
        {
            int raw = (int)archetype;
            if (raw < (int)ZombieArchetype.Shambler || raw > (int)ZombieArchetype.SignalHusk)
                return ZombieArchetype.Shambler;
            return archetype;
        }

        public static ZombieAnimState SanitizeAnimState(ZombieAnimState animState)
        {
            byte raw = (byte)animState;
            if (raw > (byte)ZombieAnimState.Turn)
                return ZombieAnimState.Idle;
            return animState;
        }
    }

    /// <summary>
    /// Monotonic bit-transition evaluator for remote zombie DismemberMask, Head-Pop, and Crawler state (S025 WP-05).
    /// </summary>
    public readonly struct ZombieDismemberTransition
    {
        public byte PreviousMask { get; }
        public byte ResultingMask { get; }
        public byte NewlySeveredFlags { get; }
        public bool HeadPoppedNow { get; }
        public bool LeftArmSeveredNow { get; }
        public bool RightArmSeveredNow { get; }
        public bool LeftLegSeveredNow { get; }
        public bool RightLegSeveredNow { get; }
        public bool ConvertedToCrawlerNow { get; }
        public bool IsCrawler { get; }
        public bool IsHeadPopped { get; }
        public bool IsDead { get; }
        public bool AnyLimbSeveredNow => NewlySeveredFlags != DismemberFlags.None;

        public ZombieDismemberTransition(
            byte previousMask,
            byte resultingMask,
            byte newlySeveredFlags,
            bool headPoppedNow,
            bool leftArmSeveredNow,
            bool rightArmSeveredNow,
            bool leftLegSeveredNow,
            bool rightLegSeveredNow,
            bool convertedToCrawlerNow,
            bool isCrawler,
            bool isHeadPopped,
            bool isDead)
        {
            PreviousMask = previousMask;
            ResultingMask = resultingMask;
            NewlySeveredFlags = newlySeveredFlags;
            HeadPoppedNow = headPoppedNow;
            LeftArmSeveredNow = leftArmSeveredNow;
            RightArmSeveredNow = rightArmSeveredNow;
            LeftLegSeveredNow = leftLegSeveredNow;
            RightLegSeveredNow = rightLegSeveredNow;
            ConvertedToCrawlerNow = convertedToCrawlerNow;
            IsCrawler = isCrawler;
            IsHeadPopped = isHeadPopped;
            IsDead = isDead;
        }

        public static ZombieDismemberTransition Evaluate(
            ZombieArchetype archetype,
            byte previousMask,
            bool wasCrawler,
            byte incomingMask,
            ZombieAnimState incomingAnimState,
            byte healthRatioByte)
        {
            byte prev = (byte)(previousMask & DismemberFlags.ValidMask);
            byte incoming = (byte)(incomingMask & DismemberFlags.ValidMask);
            byte resulting = (byte)(prev | incoming);
            byte newlySevered = (byte)(resulting & ~prev);

            bool isDead = incomingAnimState == ZombieAnimState.Dead || healthRatioByte == 0;
            bool canCrawl = archetype != ZombieArchetype.SignalHusk;
            bool isCrawler = !isDead && canCrawl && (
                wasCrawler ||
                incomingAnimState == ZombieAnimState.Crawl ||
                DismemberFlags.HasAnyLeg(resulting));
            bool convertedToCrawlerNow = !wasCrawler && isCrawler;

            return new ZombieDismemberTransition(
                previousMask: prev,
                resultingMask: resulting,
                newlySeveredFlags: newlySevered,
                headPoppedNow: (newlySevered & DismemberFlags.Head) != 0,
                leftArmSeveredNow: (newlySevered & DismemberFlags.LArm) != 0,
                rightArmSeveredNow: (newlySevered & DismemberFlags.RArm) != 0,
                leftLegSeveredNow: (newlySevered & DismemberFlags.LLeg) != 0,
                rightLegSeveredNow: (newlySevered & DismemberFlags.RLeg) != 0,
                convertedToCrawlerNow: convertedToCrawlerNow,
                isCrawler: isCrawler,
                isHeadPopped: DismemberFlags.HasHead(resulting),
                isDead: isDead);
        }
    }

    public enum PlayerSnapshotStance : byte
    {
        Standing = 0,
        Sprinting = 1,
        Crouching = 2,
        Airborne = 3
    }

    [Flags]
    public enum PlayerSnapshotFlags : byte
    {
        None = 0,
        Downed = 1 << 0,
        Bleeding = 1 << 1,
        Flashlight = 1 << 2,
        Ads = 1 << 3,
        Reloading = 1 << 4,
        Crouching = 1 << 5,
        Sprinting = 1 << 6,
        Airborne = 1 << 7
    }

    public readonly struct PlayerSnapshotEntry : IEquatable<PlayerSnapshotEntry>
    {
        public byte Slot { get; }
        public Vec3 Position { get; }
        public float PosX => Position.X;
        public float PosY => Position.Y;
        public float PosZ => Position.Z;
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public PlayerSnapshotStance Stance { get; }
        public byte WeaponIndex { get; }
        public WeaponId ActiveWeaponId => CoopWeaponIndexMap.FromByte(WeaponIndex);
        public OverclockTier OverclockTier { get; }
        public PlayerSnapshotFlags Flags { get; }
        public byte AckInputTickLow { get; }
        public bool HasAckInputTick { get; }

        public bool IsDowned => (Flags & PlayerSnapshotFlags.Downed) != 0;
        public bool IsDead => IsDowned && Stance == PlayerSnapshotStance.Airborne;
        public bool IsBleeding => (Flags & PlayerSnapshotFlags.Bleeding) != 0 && !IsDead;
        public bool IsFlashlightOn => (Flags & PlayerSnapshotFlags.Flashlight) != 0 && !IsDead;
        public bool IsAiming => (Flags & PlayerSnapshotFlags.Ads) != 0 && !IsDowned && !IsDead;
        public bool IsReloading => (Flags & PlayerSnapshotFlags.Reloading) != 0 && !IsDowned && !IsDead;
        public bool IsCrouching => !IsDowned && !IsDead && Stance == PlayerSnapshotStance.Crouching;
        public bool IsSprinting => !IsDowned && !IsDead && Stance == PlayerSnapshotStance.Sprinting;
        public bool IsGrounded => IsDowned || IsDead || Stance != PlayerSnapshotStance.Airborne;

        public PlayerSnapshotEntry(
            byte slot,
            Vec3 position,
            float yawDeg,
            float pitchDeg,
            PlayerSnapshotStance stance,
            byte weaponIndex,
            OverclockTier overclockTier,
            PlayerSnapshotFlags flags,
            byte ackInputTickLow = 0,
            bool hasAckInputTick = false)
        {
            Slot = slot;
            Position = new Vec3(
                SanitizeFinite(position.X),
                SanitizeFinite(position.Y),
                SanitizeFinite(position.Z));
            YawDeg = WrapYawDeg(yawDeg);
            PitchDeg = ClampPitchDeg(pitchDeg);
            Stance = (PlayerSnapshotStance)((byte)stance & 0x03);
            WeaponIndex = (byte)(weaponIndex & 0x07);

            int oc = (int)overclockTier;
            if (oc < (int)OverclockTier.Tier0) oc = (int)OverclockTier.Tier0;
            else if (oc > (int)OverclockTier.Tier3) oc = (int)OverclockTier.Tier3;
            OverclockTier = (OverclockTier)oc;

            PlayerSnapshotFlags syncedFlags = flags & ~(
                PlayerSnapshotFlags.Crouching |
                PlayerSnapshotFlags.Sprinting |
                PlayerSnapshotFlags.Airborne);
            switch (Stance)
            {
                case PlayerSnapshotStance.Sprinting:
                    syncedFlags |= PlayerSnapshotFlags.Sprinting;
                    break;
                case PlayerSnapshotStance.Crouching:
                    syncedFlags |= PlayerSnapshotFlags.Crouching;
                    break;
                case PlayerSnapshotStance.Airborne:
                    syncedFlags |= PlayerSnapshotFlags.Airborne;
                    break;
            }

            Flags = syncedFlags;
            AckInputTickLow = ackInputTickLow;
            HasAckInputTick = hasAckInputTick;
        }

        public static PlayerSnapshotEntry FromSnapshotState(in PlayerSnapshotState state)
        {
            PlayerSnapshotFlags flags = state.Flags;
            if (state.IsDowned)
                flags |= PlayerSnapshotFlags.Downed;
            else
                flags &= ~PlayerSnapshotFlags.Downed;

            return new PlayerSnapshotEntry(
                state.Slot,
                new Vec3(state.PosX, state.PosY, state.PosZ),
                state.YawDeg,
                state.PitchDeg,
                (PlayerSnapshotStance)(state.Stance & 0x03),
                state.ActiveWeaponSlot,
                state.OverclockTier,
                flags,
                state.AckInputTickLow,
                state.HasAckInputTick);
        }

        public PlayerSnapshotState ToSnapshotState()
        {
            return new PlayerSnapshotState(
                Slot,
                Position.X,
                Position.Y,
                Position.Z,
                YawDeg,
                PitchDeg,
                (byte)Stance,
                WeaponIndex,
                IsDowned,
                AckInputTickLow,
                HasAckInputTick,
                OverclockTier,
                Flags);
        }

        public bool Equals(PlayerSnapshotEntry other)
        {
            return Slot == other.Slot
                && Position.Equals(other.Position)
                && YawDeg.Equals(other.YawDeg)
                && PitchDeg.Equals(other.PitchDeg)
                && Stance == other.Stance
                && WeaponIndex == other.WeaponIndex
                && OverclockTier == other.OverclockTier
                && Flags == other.Flags
                && AckInputTickLow == other.AckInputTickLow
                && HasAckInputTick == other.HasAckInputTick;
        }

        public override bool Equals(object obj) => obj is PlayerSnapshotEntry other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Slot.GetHashCode();
                hash = (hash * 397) ^ Position.GetHashCode();
                hash = (hash * 397) ^ YawDeg.GetHashCode();
                hash = (hash * 397) ^ PitchDeg.GetHashCode();
                hash = (hash * 397) ^ ((int)Stance);
                hash = (hash * 397) ^ WeaponIndex;
                hash = (hash * 397) ^ ((int)OverclockTier);
                hash = (hash * 397) ^ ((int)Flags);
                hash = (hash * 397) ^ AckInputTickLow;
                hash = (hash * 397) ^ HasAckInputTick.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(PlayerSnapshotEntry left, PlayerSnapshotEntry right) => left.Equals(right);
        public static bool operator !=(PlayerSnapshotEntry left, PlayerSnapshotEntry right) => !left.Equals(right);

        internal static float SanitizeFinite(float v) => (float.IsNaN(v) || float.IsInfinity(v)) ? 0f : v;

        internal static float WrapYawDeg(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg))
                return 0f;
            float wrapped = deg % 360f;
            if (wrapped < 0f) wrapped += 360f;
            if (wrapped >= 360f) wrapped = 0f;
            return wrapped;
        }

        internal static float ClampPitchDeg(float deg)
        {
            if (float.IsNaN(deg))
                return 0f;
            if (float.IsPositiveInfinity(deg) || deg > 90f)
                return 90f;
            if (float.IsNegativeInfinity(deg) || deg < -90f)
                return -90f;
            return deg;
        }
    }

    public readonly struct PlayerSnapshotState
    {
        public byte Slot { get; }
        public float PosX { get; }
        public float PosY { get; }
        public float PosZ { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public byte Stance { get; }
        public byte ActiveWeaponSlot { get; }
        public bool IsDowned { get; }
        public byte AckInputTickLow { get; }
        public bool HasAckInputTick { get; }
        public OverclockTier OverclockTier { get; }
        public PlayerSnapshotFlags Flags { get; }

        public PlayerSnapshotStance StanceKind => (PlayerSnapshotStance)(Stance & 0x03);
        public WeaponId ActiveWeaponId => CoopWeaponIndexMap.FromByte((byte)(ActiveWeaponSlot & 0x07));
        public bool IsDead => IsDowned && StanceKind == PlayerSnapshotStance.Airborne;
        public bool IsBleeding => (Flags & PlayerSnapshotFlags.Bleeding) != 0 && !IsDead;
        public bool IsFlashlightOn => (Flags & PlayerSnapshotFlags.Flashlight) != 0 && !IsDead;
        public bool IsAiming => (Flags & PlayerSnapshotFlags.Ads) != 0 && !IsDowned && !IsDead;
        public bool IsReloading => (Flags & PlayerSnapshotFlags.Reloading) != 0 && !IsDowned && !IsDead;
        public bool IsCrouching => !IsDowned && !IsDead && StanceKind == PlayerSnapshotStance.Crouching;
        public bool IsSprinting => !IsDowned && !IsDead && StanceKind == PlayerSnapshotStance.Sprinting;
        public bool IsGrounded => IsDowned || IsDead || StanceKind != PlayerSnapshotStance.Airborne;

        public PlayerSnapshotState(
            byte slot,
            float posX,
            float posY,
            float posZ,
            float yawDeg,
            float pitchDeg,
            byte stance,
            byte activeWeaponSlot,
            bool isDowned,
            byte ackInputTickLow = 0,
            bool hasAckInputTick = false)
            : this(
                slot,
                posX,
                posY,
                posZ,
                yawDeg,
                pitchDeg,
                stance,
                activeWeaponSlot,
                isDowned,
                ackInputTickLow,
                hasAckInputTick,
                OverclockTier.Tier0,
                isDowned ? PlayerSnapshotFlags.Downed : PlayerSnapshotFlags.None)
        {
        }

        public PlayerSnapshotState(
            byte slot,
            float posX,
            float posY,
            float posZ,
            float yawDeg,
            float pitchDeg,
            byte stance,
            byte activeWeaponSlot,
            bool isDowned,
            byte ackInputTickLow,
            bool hasAckInputTick,
            OverclockTier overclockTier,
            PlayerSnapshotFlags flags)
        {
            Slot = slot;
            PosX = posX;
            PosY = posY;
            PosZ = posZ;
            YawDeg = yawDeg;
            PitchDeg = pitchDeg;
            Stance = stance;
            ActiveWeaponSlot = activeWeaponSlot;
            AckInputTickLow = ackInputTickLow;
            HasAckInputTick = hasAckInputTick;

            int oc = (int)overclockTier;
            if (oc < (int)OverclockTier.Tier0) oc = (int)OverclockTier.Tier0;
            else if (oc > (int)OverclockTier.Tier3) oc = (int)OverclockTier.Tier3;
            OverclockTier = (OverclockTier)oc;

            bool resolvedDowned = isDowned || (flags & PlayerSnapshotFlags.Downed) != 0;
            IsDowned = resolvedDowned;

            PlayerSnapshotFlags syncedFlags = flags & ~(
                PlayerSnapshotFlags.Downed |
                PlayerSnapshotFlags.Crouching |
                PlayerSnapshotFlags.Sprinting |
                PlayerSnapshotFlags.Airborne);
            if (resolvedDowned)
                syncedFlags |= PlayerSnapshotFlags.Downed;

            switch ((PlayerSnapshotStance)(stance & 0x03))
            {
                case PlayerSnapshotStance.Sprinting:
                    syncedFlags |= PlayerSnapshotFlags.Sprinting;
                    break;
                case PlayerSnapshotStance.Crouching:
                    syncedFlags |= PlayerSnapshotFlags.Crouching;
                    break;
                case PlayerSnapshotStance.Airborne:
                    syncedFlags |= PlayerSnapshotFlags.Airborne;
                    break;
            }

            Flags = syncedFlags;
        }

        public PlayerSnapshotEntry ToEntry()
        {
            PlayerSnapshotState self = this;
            return PlayerSnapshotEntry.FromSnapshotState(in self);
        }
    }

    public static class CoopWeaponIndexMap
    {
        public const int WeaponCount = 7;

        public static byte ToByte(WeaponId weaponId)
        {
            switch (weaponId.Value)
            {
                case "wpn_m9_9mm": return 0;
                case "wpn_357_revolver": return 1;
                case "wpn_compact_45": return 2;
                case "wpn_m870_pump": return 3;
                case "wpn_ar556_carbine": return 4;
                case "wpn_mk14_scout": return 5;
                case "wpn_arc_disruptor": return 6;
                default: return 0;
            }
        }

        public static WeaponId FromByte(byte index)
        {
            switch (index)
            {
                case 0: return new WeaponId("wpn_m9_9mm");
                case 1: return new WeaponId("wpn_357_revolver");
                case 2: return new WeaponId("wpn_compact_45");
                case 3: return new WeaponId("wpn_m870_pump");
                case 4: return new WeaponId("wpn_ar556_carbine");
                case 5: return new WeaponId("wpn_mk14_scout");
                case 6: return new WeaponId("wpn_arc_disruptor");
                default: return new WeaponId("wpn_m9_9mm");
            }
        }
    }

    public readonly struct FireCommandPacket
    {
        public const byte FlagAiming = 1 << 0;
        public const byte FlagDeadEye = 1 << 1;
        public const byte FlagHollowPoint = 1 << 2;

        public int ShotId { get; }
        public byte PlayerSlot { get; }
        public int ClientTick { get; }
        public Vec3 Origin { get; }
        public Vec3 Direction { get; }
        public byte WeaponIndex { get; }
        public OverclockTier OverclockTier { get; }
        public AmmoModType AmmoMod { get; }
        public byte Flags { get; }
        public float MaxRangeMeters { get; }
        public float SubTickAlpha { get; }

        public bool IsAiming => (Flags & FlagAiming) != 0;
        public bool HasDeadEye => (Flags & FlagDeadEye) != 0;
        public bool HasHollowPoint => (Flags & FlagHollowPoint) != 0;

        public FireCommandPacket(int shotId, byte playerSlot, int clientTick, Vec3 origin, Vec3 direction)
            : this(
                shotId,
                playerSlot,
                clientTick,
                origin,
                direction,
                weaponIndex: 0,
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                flags: 0,
                maxRangeMeters: 75f,
                subTickAlpha: 0f)
        {
        }

        public FireCommandPacket(
            int shotId,
            byte playerSlot,
            int clientTick,
            Vec3 origin,
            Vec3 direction,
            byte weaponIndex,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            byte flags,
            float maxRangeMeters,
            float subTickAlpha = 0f)
        {
            ShotId = shotId;
            PlayerSlot = playerSlot;
            ClientTick = clientTick;
            Origin = origin;
            Direction = direction;
            WeaponIndex = weaponIndex;
            OverclockTier = overclockTier;
            AmmoMod = ammoMod;
            Flags = flags;
            MaxRangeMeters = maxRangeMeters;
            SubTickAlpha = subTickAlpha;
        }
    }

    public readonly struct HitConfirmPacket
    {
        public int ShotId { get; }
        public int TargetEntityId { get; }
        public bool Confirmed { get; }
        public bool IsHeadshot { get; }
        public int SignalPointsDelta { get; }
        public HitFeedbackTier HitTier { get; }
        public HitZoneKind HitZone { get; }
        public byte DismemberMask { get; }
        public bool Killed { get; }
        public bool Dismembered { get; }
        public bool HeadPopped { get; }
        public bool IsArmorDeflect { get; }
        public bool WasRewindClamped { get; }
        public Vec3 HitPoint { get; }
        public Vec3 HitNormal { get; }
        public int RewoundServerTick { get; }

        public HitConfirmPacket(int shotId, int targetEntityId, bool confirmed, bool isHeadshot, int signalPointsDelta)
            : this(
                shotId,
                targetEntityId,
                confirmed,
                isHeadshot,
                signalPointsDelta,
                confirmed ? (isHeadshot ? HitFeedbackTier.CriticalHead : HitFeedbackTier.Body) : HitFeedbackTier.None,
                isHeadshot ? HitZoneKind.Head : HitZoneKind.Torso,
                dismemberMask: 0,
                killed: false,
                dismembered: false,
                headPopped: false,
                isArmorDeflect: false,
                wasRewindClamped: false,
                hitPoint: default,
                hitNormal: new Vec3(0f, 0f, -1f),
                rewoundServerTick: 0)
        {
        }

        public HitConfirmPacket(
            int shotId,
            int targetEntityId,
            bool confirmed,
            bool isHeadshot,
            int signalPointsDelta,
            HitFeedbackTier hitTier,
            HitZoneKind hitZone,
            byte dismemberMask,
            bool killed,
            bool dismembered,
            bool headPopped,
            bool isArmorDeflect,
            bool wasRewindClamped,
            Vec3 hitPoint,
            Vec3 hitNormal,
            int rewoundServerTick)
        {
            ShotId = shotId;
            TargetEntityId = targetEntityId;
            Confirmed = confirmed;
            IsHeadshot = isHeadshot;
            SignalPointsDelta = signalPointsDelta;
            HitTier = hitTier;
            HitZone = hitZone;
            DismemberMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            Killed = killed;
            Dismembered = dismembered;
            HeadPopped = headPopped;
            IsArmorDeflect = isArmorDeflect;
            WasRewindClamped = wasRewindClamped;
            HitPoint = hitPoint;
            HitNormal = hitNormal;
            RewoundServerTick = rewoundServerTick;
        }
    }

    public readonly struct LimbSeverPacket
    {
        public int EntityId { get; }
        public byte NewDismemberMask { get; }
        public bool ConvertedToCrawler { get; }
        public HitZoneKind HitZone { get; }
        public Vec3 HitPoint { get; }
        public Vec3 HitDirection { get; }

        public LimbSeverPacket(int entityId, byte newDismemberMask, bool convertedToCrawler)
            : this(entityId, newDismemberMask, convertedToCrawler, HitZoneKind.LeftLeg, default, new Vec3(0f, 0f, 1f))
        {
        }

        public LimbSeverPacket(
            int entityId,
            byte newDismemberMask,
            bool convertedToCrawler,
            HitZoneKind hitZone,
            Vec3 hitPoint,
            Vec3 hitDirection)
        {
            EntityId = entityId;
            NewDismemberMask = (byte)(newDismemberMask & DismemberFlags.ValidMask);
            ConvertedToCrawler = convertedToCrawler;
            HitZone = hitZone;
            HitPoint = hitPoint;
            HitDirection = hitDirection;
        }
    }

    /// <summary>
    /// Quantized zero-allocation binary snapshot serializer for 1-4P + <=40 zombies (REQ-NET-001).
    /// ArenaHalfExtent = 160m -> 16-bit signed position gives ~0.0049m precision; 8-bit yaw gives ~1.41 deg.
    /// </summary>
    public static class CoopSnapshotCodec
    {
        public const float ArenaHalfExtentMeters = 160f;
        public const float VerticalHalfExtentMeters = 64f;
        public const int MaxPlayers = 4;
        public const int MaxZombies = 40;
        public const int HeaderBytes = 7;
        public const int PlayerStrideBytes = 11;
        public const int ZombieStrideBytes = 12;
        public const byte ProtocolVersionV1 = 1;
        public const byte ProtocolVersionV2 = 2;
        public const int FixedTickRateHz = 30;
        public const float FixedTickStepSeconds = 1f / FixedTickRateHz;
        public const double FixedTickStepSecondsDouble = 1.0 / FixedTickRateHz;
        public const float HorizontalQuantizationStepMeters = ArenaHalfExtentMeters / 32767f;
        public const float VerticalQuantizationStepMeters = VerticalHalfExtentMeters / 32767f;
        public const double BandwidthBudgetKilobytesPerSecond = 80.0;

        // Header (7 bytes) + 4 players * 11 bytes + 40 zombies * 11 bytes = 491 bytes max per 30Hz tick!
        public const int MaxSnapshotBytes = HeaderBytes + MaxPlayers * PlayerStrideBytes + MaxZombies * 11;
        // Header (7 bytes) + 4 players * 11 bytes + 40 zombies * 12 bytes = 531 bytes max per 30Hz tick!
        public const int MaxSnapshotWithHealthBytes = HeaderBytes + MaxPlayers * PlayerStrideBytes + MaxZombies * ZombieStrideBytes;

        public static int ComputeSnapshotByteLength(int playerCount, int zombieCount)
        {
            int clampedPlayers = Math.Max(0, Math.Min(MaxPlayers, playerCount));
            int clampedZombies = Math.Max(0, Math.Min(MaxZombies, zombieCount));
            return HeaderBytes + clampedPlayers * PlayerStrideBytes + clampedZombies * ZombieStrideBytes;
        }

        public static short QuantizePosition16(float value, float halfExtent)
        {
            return QuantizeCoord(value, halfExtent);
        }

        public static float DequantizePosition16(short raw, float halfExtent)
        {
            return DequantizeCoord(raw, halfExtent);
        }

        public static short QuantizeHorizontal(float meters)
        {
            return QuantizeCoord(meters, ArenaHalfExtentMeters);
        }

        public static float DequantizeHorizontal(short raw)
        {
            return DequantizeCoord(raw, ArenaHalfExtentMeters);
        }

        public static short QuantizeVertical(float meters)
        {
            return QuantizeCoord(meters, VerticalHalfExtentMeters);
        }

        public static float DequantizeVertical(short raw)
        {
            return DequantizeCoord(raw, VerticalHalfExtentMeters);
        }

        public static int EncodeSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies,
            byte[] buffer)
        {
            if (buffer == null || buffer.Length < MaxSnapshotBytes)
                throw new ArgumentException($"Buffer must be at least {MaxSnapshotBytes} bytes.", nameof(buffer));

            int playerCount = players != null ? Math.Min(players.Count, MaxPlayers) : 0;
            int zombieCount = zombies != null ? Math.Min(zombies.Count, MaxZombies) : 0;

            int o = 0;
            WriteInt32(buffer, ref o, serverTick);
            buffer[o++] = (byte)playerCount;
            buffer[o++] = (byte)zombieCount;
            buffer[o++] = 1; // protocol version

            for (int i = 0; i < playerCount; i++)
            {
                PlayerSnapshotState p = players[i];
                buffer[o++] = p.Slot;
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(p.YawDeg);
                buffer[o++] = QuantizePitchByte(p.PitchDeg);
                byte packedFlags = (byte)((p.Stance & 0x03) | ((p.ActiveWeaponSlot & 0x07) << 2) | (p.IsDowned ? 0x20 : 0));
                buffer[o++] = packedFlags;
                buffer[o++] = 0; // reserved alignment
            }

            for (int i = 0; i < zombieCount; i++)
            {
                ZombieReplicationState z = zombies[i];
                WriteUInt16(buffer, ref o, (ushort)(z.EntityId & 0xFFFF));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(z.YawDeg);
                byte packedMeta = (byte)(((int)z.Archetype & 0x07) | (((int)z.AnimState & 0x0F) << 3) | ((z.DismemberMask != 0 ? 1 : 0) << 7));
                buffer[o++] = packedMeta;
                buffer[o++] = z.DismemberMask;
                // Overwrite reserved? Total = 2+2+2+2+1+1+1 = 11 bytes per zombie + HealthRatioByte:
                // Pack AnimState (3 bits) + Archetype (3 bits) + HealthQuantized(2 bits)? Better: use 12 bytes per zombie!
                // Wait: MaxSnapshotBytes = 7 + 4*11 + 40*12 = 531 bytes -> still only 15.9 KB/s at 30Hz!
            }

            return o;
        }

        public static void EncodeSnapshotWithHealth(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies,
            byte[] buffer,
            out int bytesWritten)
        {
            if (buffer == null || buffer.Length < MaxSnapshotWithHealthBytes)
                throw new ArgumentException("Buffer too small for snapshot.", nameof(buffer));

            EncodeSnapshotWithHealth(unchecked((uint)serverTick), players, zombies, new Span<byte>(buffer), out bytesWritten);
        }

        public static void EncodeSnapshotWithHealth(
            uint serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies,
            Span<byte> buffer,
            out int bytesWritten)
        {
            if (buffer.Length < MaxSnapshotWithHealthBytes)
                throw new ArgumentException("Buffer too small for snapshot.", nameof(buffer));

            int playerCount = players != null ? Math.Min(players.Count, MaxPlayers) : 0;
            int zombieCount = zombies != null ? Math.Min(zombies.Count, MaxZombies) : 0;

            int o = 0;
            WriteUInt32(buffer, ref o, serverTick);
            buffer[o++] = (byte)playerCount;
            buffer[o++] = (byte)zombieCount;
            buffer[o++] = ProtocolVersionV2; // protocol v2 (12B/zombie with full DismemberMask + HealthRatioByte)

            for (int i = 0; i < playerCount; i++)
            {
                PlayerSnapshotState p = players[i];
                byte slotAndExt = (byte)((p.Slot & 0x07)
                    | (((int)p.OverclockTier & 0x03) << 3)
                    | (p.IsBleeding ? 0x20 : 0)
                    | (p.IsFlashlightOn ? 0x40 : 0)
                    | (p.IsReloading ? 0x80 : 0));
                buffer[o++] = slotAndExt;
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(p.YawDeg);
                buffer[o++] = QuantizePitchByte(p.PitchDeg);
                byte packedFlags = (byte)((p.Stance & 0x03)
                    | ((p.ActiveWeaponSlot & 0x07) << 2)
                    | (p.IsDowned ? 0x20 : 0)
                    | (p.HasAckInputTick ? 0x40 : 0)
                    | (p.IsAiming ? 0x80 : 0));
                buffer[o++] = packedFlags;
                buffer[o++] = p.HasAckInputTick ? p.AckInputTickLow : (byte)0;
            }

            for (int i = 0; i < zombieCount; i++)
            {
                ZombieReplicationState z = zombies[i];
                WriteUInt16(buffer, ref o, (ushort)(z.EntityId & 0xFFFF));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(z.YawDeg);
                byte packedMeta = (byte)(((int)z.Archetype & 0x0F) | (((int)z.AnimState & 0x0F) << 4));
                buffer[o++] = packedMeta;
                buffer[o++] = z.DismemberMask;
                buffer[o++] = z.HealthRatioByte;
            }

            bytesWritten = o;
        }

        public static bool TryPeekHeader(
            ReadOnlySpan<byte> buffer,
            out uint serverTick,
            out int playerCount,
            out int zombieCount,
            out byte protocolVersion)
        {
            if (buffer.Length < HeaderBytes)
            {
                serverTick = 0u;
                playerCount = 0;
                zombieCount = 0;
                protocolVersion = 0;
                return false;
            }

            int o = 0;
            serverTick = ReadUInt32(buffer, ref o);
            playerCount = buffer[o++];
            zombieCount = buffer[o++];
            protocolVersion = buffer[o];
            return true;
        }

        public static bool TryDecodeSnapshotWithHealth(
            byte[] buffer,
            int length,
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            if (buffer == null || length < HeaderBytes || length > buffer.Length)
            {
                serverTick = 0;
                return false;
            }

            bool ok = TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(buffer, 0, length),
                out uint unsignedTick,
                playersOut,
                zombiesOut);
            serverTick = ok ? unchecked((int)unsignedTick) : 0;
            return ok;
        }

        public static bool TryDecodeSnapshotWithHealth(
            ReadOnlySpan<byte> buffer,
            out uint serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0u;
            if (!TryPeekHeader(buffer, out uint headerTick, out int playerCount, out int zombieCount, out byte proto))
                return false;

            if (proto != ProtocolVersionV2 || playerCount > MaxPlayers || zombieCount > MaxZombies)
                return false;

            int expectedLen = HeaderBytes + playerCount * PlayerStrideBytes + zombieCount * ZombieStrideBytes;
            if (buffer.Length < expectedLen)
                return false;

            serverTick = headerTick;
            playersOut?.Clear();
            zombiesOut?.Clear();

            int o = HeaderBytes;
            for (int i = 0; i < playerCount; i++)
            {
                byte slotAndExt = buffer[o++];
                byte slot = (byte)(slotAndExt & 0x07);
                OverclockTier ocTier = (OverclockTier)((slotAndExt >> 3) & 0x03);
                bool isBleeding = (slotAndExt & 0x20) != 0;
                bool isFlashlight = (slotAndExt & 0x40) != 0;
                bool isReloading = (slotAndExt & 0x80) != 0;

                float x = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float y = DequantizeCoord(ReadInt16(buffer, ref o), VerticalHalfExtentMeters);
                float z = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float yaw = DequantizeAngleByte(buffer[o++]);
                float pitch = DequantizePitchByte(buffer[o++]);
                byte flags = buffer[o++];
                byte ackInputTickLow = buffer[o++];

                byte stance = (byte)(flags & 0x03);
                byte weaponSlot = (byte)((flags >> 2) & 0x07);
                bool isDowned = (flags & 0x20) != 0;
                bool hasAckInputTick = (flags & 0x40) != 0;
                bool isAds = (flags & 0x80) != 0;

                PlayerSnapshotFlags decodedFlags = PlayerSnapshotFlags.None;
                if (isDowned) decodedFlags |= PlayerSnapshotFlags.Downed;
                if (isBleeding) decodedFlags |= PlayerSnapshotFlags.Bleeding;
                if (isFlashlight) decodedFlags |= PlayerSnapshotFlags.Flashlight;
                if (isAds) decodedFlags |= PlayerSnapshotFlags.Ads;
                if (isReloading) decodedFlags |= PlayerSnapshotFlags.Reloading;

                switch ((PlayerSnapshotStance)stance)
                {
                    case PlayerSnapshotStance.Sprinting:
                        decodedFlags |= PlayerSnapshotFlags.Sprinting;
                        break;
                    case PlayerSnapshotStance.Crouching:
                        decodedFlags |= PlayerSnapshotFlags.Crouching;
                        break;
                    case PlayerSnapshotStance.Airborne:
                        decodedFlags |= PlayerSnapshotFlags.Airborne;
                        break;
                }

                playersOut?.Add(new PlayerSnapshotState(
                    slot, x, y, z, yaw, pitch,
                    stance,
                    weaponSlot,
                    isDowned,
                    hasAckInputTick ? ackInputTickLow : (byte)0,
                    hasAckInputTick,
                    ocTier,
                    decodedFlags));
            }

            for (int i = 0; i < zombieCount; i++)
            {
                int entityId = ReadUInt16(buffer, ref o);
                float x = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float y = DequantizeCoord(ReadInt16(buffer, ref o), VerticalHalfExtentMeters);
                float z = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float yaw = DequantizeAngleByte(buffer[o++]);
                byte meta = buffer[o++];
                byte mask = buffer[o++];
                byte hp = buffer[o++];
                zombiesOut?.Add(new ZombieReplicationState(
                    entityId,
                    (ZombieArchetype)(meta & 0x0F),
                    x, y, z, yaw,
                    (ZombieAnimState)((meta >> 4) & 0x0F),
                    mask,
                    hp));
            }

            return true;
        }

        public static bool TryEncodeZombieEntry12B(in ZombieSnapshotEntry entry, Span<byte> destination)
        {
            if (destination.Length < ZombieStrideBytes)
                return false;

            int o = 0;
            WriteUInt16(destination, ref o, entry.NetworkEntityId);
            WriteInt16(destination, ref o, QuantizeCoord(entry.PosX, ArenaHalfExtentMeters));
            WriteInt16(destination, ref o, QuantizeCoord(entry.PosY, VerticalHalfExtentMeters));
            WriteInt16(destination, ref o, QuantizeCoord(entry.PosZ, ArenaHalfExtentMeters));
            destination[o++] = QuantizeAngleByte(entry.YawDeg);
            byte packedMeta = (byte)(((int)entry.Archetype & 0x0F) | (((int)entry.AnimState & 0x0F) << 4));
            destination[o++] = packedMeta;
            destination[o++] = entry.DismemberMask;
            destination[o] = entry.HealthRatioByte;
            return true;
        }

        public static bool TryDecodeZombieEntry12B(ReadOnlySpan<byte> source, out ZombieSnapshotEntry entry)
        {
            if (source.Length < ZombieStrideBytes)
            {
                entry = default;
                return false;
            }

            int o = 0;
            int entityId = ReadUInt16(source, ref o);
            float x = DequantizeCoord(ReadInt16(source, ref o), ArenaHalfExtentMeters);
            float y = DequantizeCoord(ReadInt16(source, ref o), VerticalHalfExtentMeters);
            float z = DequantizeCoord(ReadInt16(source, ref o), ArenaHalfExtentMeters);
            float yaw = DequantizeAngleByte(source[o++]);
            byte meta = source[o++];
            byte mask = source[o++];
            byte hp = source[o];

            entry = new ZombieSnapshotEntry(
                entityId,
                (ZombieArchetype)(meta & 0x0F),
                new Vec3(x, y, z),
                yaw,
                (ZombieAnimState)((meta >> 4) & 0x0F),
                mask,
                hp);
            return true;
        }

        private static short QuantizeCoord(float value, float halfExtent)
        {
            if (float.IsNaN(value) || float.IsNaN(halfExtent) || halfExtent <= 0f)
                return 0;
            if (float.IsPositiveInfinity(value))
                return 32767;
            if (float.IsNegativeInfinity(value))
                return -32767;

            float clamped = Math.Max(-halfExtent, Math.Min(halfExtent, value));
            return (short)Math.Round((clamped / halfExtent) * 32767f);
        }

        private static float DequantizeCoord(short raw, float halfExtent)
        {
            if (halfExtent <= 0f || float.IsNaN(halfExtent))
                return 0f;
            return (raw / 32767f) * halfExtent;
        }

        private static byte QuantizeAngleByte(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg))
                return 0;

            float wrapped = deg % 360f;
            if (wrapped < 0f) wrapped += 360f;
            return (byte)Math.Round((wrapped / 360f) * 255f);
        }

        private static float DequantizeAngleByte(byte b) => (b / 255f) * 360f;

        private static byte QuantizePitchByte(float pitchDeg)
        {
            if (float.IsNaN(pitchDeg))
                return (byte)Math.Round(0.5f * 255f);
            if (float.IsPositiveInfinity(pitchDeg))
                return 255;
            if (float.IsNegativeInfinity(pitchDeg))
                return 0;

            float clamped = Math.Max(-90f, Math.Min(90f, pitchDeg));
            return (byte)Math.Round(((clamped + 90f) / 180f) * 255f);
        }

        private static float DequantizePitchByte(byte b) => (b / 255f) * 180f - 90f;

        private static void WriteInt32(byte[] buf, ref int o, int v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
            buf[o++] = (byte)((v >> 16) & 0xFF);
            buf[o++] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteUInt32(Span<byte> buf, ref int o, uint v)
        {
            buf[o++] = (byte)(v & 0xFFu);
            buf[o++] = (byte)((v >> 8) & 0xFFu);
            buf[o++] = (byte)((v >> 16) & 0xFFu);
            buf[o++] = (byte)((v >> 24) & 0xFFu);
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> buf, ref int o)
        {
            uint v = (uint)buf[o]
                | ((uint)buf[o + 1] << 8)
                | ((uint)buf[o + 2] << 16)
                | ((uint)buf[o + 3] << 24);
            o += 4;
            return v;
        }

        private static void WriteInt16(Span<byte> buf, ref int o, short v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
        }

        private static short ReadInt16(ReadOnlySpan<byte> buf, ref int o)
        {
            short v = (short)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }

        private static void WriteUInt16(Span<byte> buf, ref int o, ushort v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
        }

        private static ushort ReadUInt16(ReadOnlySpan<byte> buf, ref int o)
        {
            ushort v = (ushort)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }
    }

    /// <summary>
    /// Deterministic fixed-rate simulation clock (30 Hz default) with double-precision accumulation
    /// and spiral-of-death hitch clamping (S021 WP-01, zero heap allocations).
    /// </summary>
    public sealed class CoopSimulationTickClock
    {
        public const int DefaultTickRateHz = CoopSnapshotCodec.FixedTickRateHz;
        public const double DefaultMaxDeltaSeconds = 0.25;
        public const int DefaultMaxTicksPerFrame = 4;

        private readonly double _fixedStepSeconds;
        private readonly double _maxDeltaSeconds;
        private readonly int _maxTicksPerFrame;
        private double _accumulatorSeconds;
        private int _pendingTicksThisFrame;
        private uint _currentTick;

        public int TickRateHz { get; }
        public double FixedStepSeconds => _fixedStepSeconds;
        public double MaxDeltaSeconds => _maxDeltaSeconds;
        public int MaxTicksPerFrame => _maxTicksPerFrame;
        public uint CurrentTick => _currentTick;
        public double AccumulatorSeconds => _accumulatorSeconds;
        public float InterpolationAlpha01 => (float)Math.Max(0.0, Math.Min(1.0, _accumulatorSeconds / _fixedStepSeconds));
        public long TotalTicksExecuted { get; private set; }
        public long TotalClampedFrames { get; private set; }
        public long TotalDroppedOverflowTicks { get; private set; }

        public CoopSimulationTickClock(
            int tickRateHz = DefaultTickRateHz,
            double maxDeltaSeconds = DefaultMaxDeltaSeconds,
            int maxTicksPerFrame = DefaultMaxTicksPerFrame)
        {
            if (tickRateHz <= 0)
                throw new ArgumentOutOfRangeException(nameof(tickRateHz), "TickRateHz must be positive.");
            if (double.IsNaN(maxDeltaSeconds) || double.IsInfinity(maxDeltaSeconds) || maxDeltaSeconds <= 0.0)
                throw new ArgumentOutOfRangeException(nameof(maxDeltaSeconds), "MaxDeltaSeconds must be positive.");
            if (maxTicksPerFrame <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxTicksPerFrame), "MaxTicksPerFrame must be positive.");

            TickRateHz = tickRateHz;
            _fixedStepSeconds = 1.0 / tickRateHz;
            _maxDeltaSeconds = maxDeltaSeconds;
            _maxTicksPerFrame = maxTicksPerFrame;
        }

        public int BeginFrame(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                _pendingTicksThisFrame = 0;
                return 0;
            }

            double clamped = deltaSeconds;
            if (clamped > _maxDeltaSeconds)
            {
                clamped = _maxDeltaSeconds;
                TotalClampedFrames++;
            }

            _accumulatorSeconds += clamped;

            int readyTicks = (int)Math.Floor(_accumulatorSeconds / _fixedStepSeconds);
            if (readyTicks > _maxTicksPerFrame)
            {
                int overflow = readyTicks - _maxTicksPerFrame;
                TotalDroppedOverflowTicks += overflow;
                _accumulatorSeconds -= overflow * _fixedStepSeconds;
                readyTicks = _maxTicksPerFrame;
            }

            _pendingTicksThisFrame = readyTicks;
            return readyTicks;
        }

        public bool TryConsumeTick(out uint serverTick)
        {
            if (_pendingTicksThisFrame <= 0)
            {
                serverTick = _currentTick;
                return false;
            }

            _pendingTicksThisFrame--;
            _accumulatorSeconds -= _fixedStepSeconds;
            if (_accumulatorSeconds < 0.0 && _accumulatorSeconds > -1e-12)
                _accumulatorSeconds = 0.0;

            _currentTick++;
            TotalTicksExecuted++;
            serverTick = _currentTick;
            return true;
        }

        public void Reset(uint initialTick = 0u)
        {
            _accumulatorSeconds = 0.0;
            _pendingTicksThisFrame = 0;
            _currentTick = initialTick;
            TotalTicksExecuted = 0L;
            TotalClampedFrames = 0L;
            TotalDroppedOverflowTicks = 0L;
        }
    }

    public enum CoopSnapshotDecodeStatus : byte
    {
        Accepted = 0,
        RejectedDuplicate = 1,
        RejectedStale = 2,
        Malformed = 3
    }

    /// <summary>
    /// Client-side monotonic tick filter rejecting duplicate and out-of-order snapshots (tick &lt;= lastTick)
    /// before payload dequantization so stale frames never overwrite newer state (S021 WP-04).
    /// </summary>
    public sealed class CoopSnapshotSequenceFilter
    {
        public bool HasReceivedSnapshot { get; private set; }
        public uint LastAcceptedTick { get; private set; }
        public long AcceptedCount { get; private set; }
        public long RejectedOutOfOrderCount => RejectedDuplicateCount + RejectedStaleCount;
        public long RejectedDuplicateCount { get; private set; }
        public long RejectedStaleCount { get; private set; }
        public long RejectedMalformedCount { get; private set; }
        public long TotalGapTicksObserved { get; private set; }
        public uint LargestGapObserved { get; private set; }

        public CoopSnapshotDecodeStatus EvaluateTick(uint incomingTick, out uint gapTicks)
        {
            gapTicks = 0u;
            if (incomingTick == 0u)
            {
                RejectedMalformedCount++;
                return CoopSnapshotDecodeStatus.Malformed;
            }

            if (!HasReceivedSnapshot)
            {
                HasReceivedSnapshot = true;
                LastAcceptedTick = incomingTick;
                AcceptedCount++;
                return CoopSnapshotDecodeStatus.Accepted;
            }

            if (incomingTick == LastAcceptedTick)
            {
                RejectedDuplicateCount++;
                return CoopSnapshotDecodeStatus.RejectedDuplicate;
            }

            if (incomingTick < LastAcceptedTick)
            {
                RejectedStaleCount++;
                return CoopSnapshotDecodeStatus.RejectedStale;
            }

            gapTicks = incomingTick - LastAcceptedTick - 1u;
            if (gapTicks > 0u)
            {
                TotalGapTicksObserved += gapTicks;
                if (gapTicks > LargestGapObserved)
                    LargestGapObserved = gapTicks;
            }

            LastAcceptedTick = incomingTick;
            AcceptedCount++;
            return CoopSnapshotDecodeStatus.Accepted;
        }

        public CoopSnapshotDecodeStatus TryDecodeMonotonic(
            ReadOnlySpan<byte> payload,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut,
            out uint serverTick)
        {
            serverTick = 0u;
            if (!CoopSnapshotCodec.TryPeekHeader(
                    payload,
                    out uint incomingTick,
                    out int playerCount,
                    out int zombieCount,
                    out byte proto))
            {
                RejectedMalformedCount++;
                return CoopSnapshotDecodeStatus.Malformed;
            }

            if (incomingTick == 0u ||
                proto != CoopSnapshotCodec.ProtocolVersionV2 ||
                playerCount > CoopSnapshotCodec.MaxPlayers ||
                zombieCount > CoopSnapshotCodec.MaxZombies)
            {
                RejectedMalformedCount++;
                return CoopSnapshotDecodeStatus.Malformed;
            }

            int expectedLen = CoopSnapshotCodec.HeaderBytes
                + playerCount * CoopSnapshotCodec.PlayerStrideBytes
                + zombieCount * CoopSnapshotCodec.ZombieStrideBytes;
            if (payload.Length < expectedLen)
            {
                RejectedMalformedCount++;
                return CoopSnapshotDecodeStatus.Malformed;
            }

            if (HasReceivedSnapshot)
            {
                if (incomingTick == LastAcceptedTick)
                {
                    serverTick = incomingTick;
                    RejectedDuplicateCount++;
                    return CoopSnapshotDecodeStatus.RejectedDuplicate;
                }

                if (incomingTick < LastAcceptedTick)
                {
                    serverTick = incomingTick;
                    RejectedStaleCount++;
                    return CoopSnapshotDecodeStatus.RejectedStale;
                }
            }

            if (!CoopSnapshotCodec.TryDecodeSnapshotWithHealth(payload, out serverTick, playersOut, zombiesOut))
            {
                RejectedMalformedCount++;
                return CoopSnapshotDecodeStatus.Malformed;
            }

            EvaluateTick(serverTick, out _);
            return CoopSnapshotDecodeStatus.Accepted;
        }

        public void Reset()
        {
            HasReceivedSnapshot = false;
            LastAcceptedTick = 0u;
            AcceptedCount = 0L;
            RejectedDuplicateCount = 0L;
            RejectedStaleCount = 0L;
            RejectedMalformedCount = 0L;
            TotalGapTicksObserved = 0L;
            LargestGapObserved = 0u;
        }
    }

    /// <summary>
    /// Zero-allocation sliding-window and cumulative snapshot bandwidth profiler (S021 WP-06).
    /// </summary>
    public sealed class CoopBandwidthWindowMeter
    {
        public const int DefaultCapacity = 128;

        private readonly double[] _timestamps;
        private readonly int[] _byteSizes;
        private readonly double _windowSeconds;
        private int _head;
        private int _tail;
        private int _count;
        private long _windowBytes;
        private double _clockSeconds;

        public double WindowSeconds => _windowSeconds;
        public double ElapsedSeconds => _clockSeconds;
        public long TotalBytes { get; private set; }
        public long TotalPackets { get; private set; }
        public int LastPayloadBytes { get; private set; }
        public int MinPayloadBytes { get; private set; }
        public int MaxPayloadBytes { get; private set; }
        public double PeakRollingKilobytesPerSecond { get; private set; }

        public double AverageKilobytesPerSecond =>
            _clockSeconds > 0.0001 ? (TotalBytes / 1024.0) / _clockSeconds : 0.0;

        public double RollingKilobytesPerSecond
        {
            get
            {
                if (_windowBytes <= 0L)
                    return 0.0;

                return (_windowBytes / 1024.0) / _windowSeconds;
            }
        }

        public bool Meets80KbpsBudget =>
            AverageKilobytesPerSecond <= CoopSnapshotCodec.BandwidthBudgetKilobytesPerSecond
            && PeakRollingKilobytesPerSecond <= CoopSnapshotCodec.BandwidthBudgetKilobytesPerSecond;

        public CoopBandwidthWindowMeter(int capacity = DefaultCapacity, double windowSeconds = 1.0)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            if (double.IsNaN(windowSeconds) || double.IsInfinity(windowSeconds) || windowSeconds <= 0.0)
                throw new ArgumentOutOfRangeException(nameof(windowSeconds), "WindowSeconds must be positive.");

            _timestamps = new double[capacity];
            _byteSizes = new int[capacity];
            _windowSeconds = windowSeconds;
        }

        public void AdvanceTime(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
                return;

            _clockSeconds += deltaSeconds;
            PruneExpiredEntries();
        }

        public void RecordPacket(int byteCount)
        {
            if (byteCount <= 0)
                return;

            TotalPackets++;
            TotalBytes += byteCount;
            LastPayloadBytes = byteCount;
            if (MinPayloadBytes == 0 || byteCount < MinPayloadBytes)
                MinPayloadBytes = byteCount;
            if (byteCount > MaxPayloadBytes)
                MaxPayloadBytes = byteCount;

            PruneExpiredEntries();

            if (_count == _timestamps.Length)
            {
                _windowBytes -= _byteSizes[_head];
                _head = (_head + 1) % _timestamps.Length;
                _count--;
            }

            _timestamps[_tail] = _clockSeconds;
            _byteSizes[_tail] = byteCount;
            _windowBytes += byteCount;
            _tail = (_tail + 1) % _timestamps.Length;
            _count++;

            double rolling = RollingKilobytesPerSecond;
            if (rolling > PeakRollingKilobytesPerSecond)
                PeakRollingKilobytesPerSecond = rolling;
        }

        public BandwidthTelemetryReport ToTelemetryReport(long totalPacketsDropped = 0L)
        {
            return new BandwidthTelemetryReport(_clockSeconds, TotalBytes, TotalPackets, totalPacketsDropped);
        }

        public string FormatSummaryInvariant()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "packets={0}, bytes={1}, lastB={2}, maxB={3}, avgKBps={4:F2}, rollingKBps={5:F2}, peakKBps={6:F2}, budgetOK={7}",
                TotalPackets,
                TotalBytes,
                LastPayloadBytes,
                MaxPayloadBytes,
                AverageKilobytesPerSecond,
                RollingKilobytesPerSecond,
                PeakRollingKilobytesPerSecond,
                Meets80KbpsBudget ? "true" : "false");
        }

        public void Reset()
        {
            _head = 0;
            _tail = 0;
            _count = 0;
            _windowBytes = 0L;
            _clockSeconds = 0.0;
            TotalBytes = 0L;
            TotalPackets = 0L;
            LastPayloadBytes = 0;
            MinPayloadBytes = 0;
            MaxPayloadBytes = 0;
            PeakRollingKilobytesPerSecond = 0.0;
            Array.Clear(_timestamps, 0, _timestamps.Length);
            Array.Clear(_byteSizes, 0, _byteSizes.Length);
        }

        private void PruneExpiredEntries()
        {
            double cutoff = _clockSeconds - _windowSeconds;
            while (_count > 0 && _timestamps[_head] < cutoff)
            {
                _windowBytes -= _byteSizes[_head];
                _head = (_head + 1) % _timestamps.Length;
                _count--;
            }

            if (_windowBytes < 0L)
                _windowBytes = 0L;
        }
    }

    public readonly struct BandwidthTelemetryReport
    {
        public double ElapsedSeconds { get; }
        public long TotalBytesSent { get; }
        public long TotalPacketsSent { get; }
        public long TotalPacketsDropped { get; }
        public double KilobytesPerSecond { get; }
        public bool Meets80KbpsBudget => KilobytesPerSecond <= 80.0;

        public BandwidthTelemetryReport(double elapsedSeconds, long totalBytesSent, long totalPacketsSent, long totalPacketsDropped)
        {
            ElapsedSeconds = elapsedSeconds;
            TotalBytesSent = totalBytesSent;
            TotalPacketsSent = totalPacketsSent;
            TotalPacketsDropped = totalPacketsDropped;
            KilobytesPerSecond = elapsedSeconds > 0.0001 ? (totalBytesSent / 1024.0) / elapsedSeconds : 0.0;
        }
    }

    /// <summary>
    /// Deterministic loopback network pipe simulating RTT, jitter, and packet loss for S002 spikes (REQ-NET-001).
    /// Uses a pre-allocated ring buffer pool for zero steady-state GC.
    /// </summary>
    public sealed class SimulatedNetworkChannel
    {
        private const int DefaultCapacity = 64;
        private const int DefaultSlotBytes = 600;

        private readonly byte[][] _slotBuffers;
        private readonly double[] _deliverAt;
        private readonly int[] _lengths;
        private readonly bool[] _occupied;
        private readonly Random _rng;
        private int _head;
        private int _tail;
        private int _count;
        private double _clockSeconds;

        public float RttMs { get; set; }
        public float JitterMs { get; set; }
        public float PacketLossRate { get; set; }
        public long TotalBytesSent { get; private set; }
        public long TotalPacketsSent { get; private set; }
        public long TotalPacketsDropped { get; private set; }

        public SimulatedNetworkChannel(float rttMs = 100f, float jitterMs = 12f, float packetLossRate = 0.02f, int seed = 2026)
        {
            RttMs = rttMs;
            JitterMs = jitterMs;
            PacketLossRate = packetLossRate;
            _rng = new Random(seed);

            _slotBuffers = new byte[DefaultCapacity][];
            _deliverAt = new double[DefaultCapacity];
            _lengths = new int[DefaultCapacity];
            _occupied = new bool[DefaultCapacity];
            for (int i = 0; i < DefaultCapacity; i++)
            {
                _slotBuffers[i] = new byte[DefaultSlotBytes];
            }
        }

        public void SendUnreliable(byte[] payload, int length)
        {
            if (payload == null)
                throw new ArgumentNullException(nameof(payload));
            if (length < 0 || length > payload.Length)
                throw new ArgumentOutOfRangeException(nameof(length));

            SendUnreliable(new ReadOnlySpan<byte>(payload, 0, length));
        }

        public void SendUnreliable(ReadOnlySpan<byte> payload)
        {
            TotalPacketsSent++;
            TotalBytesSent += payload.Length;

            if (PacketLossRate > 0f && _rng.NextDouble() < PacketLossRate)
            {
                TotalPacketsDropped++;
                return;
            }

            if (_count >= _slotBuffers.Length)
            {
                TotalPacketsDropped++;
                return;
            }

            int slot = _tail;
            if (_slotBuffers[slot].Length < payload.Length)
            {
                _slotBuffers[slot] = new byte[payload.Length];
            }

            payload.CopyTo(_slotBuffers[slot]);
            double oneWayMs = (RttMs * 0.5) + (_rng.NextDouble() * JitterMs);
            _deliverAt[slot] = _clockSeconds + (oneWayMs / 1000.0);
            _lengths[slot] = payload.Length;
            _occupied[slot] = true;
            _tail = (_tail + 1) % _slotBuffers.Length;
            _count++;
        }

        public void AdvanceTime(double deltaSeconds)
        {
            if (deltaSeconds > 0.0) _clockSeconds += deltaSeconds;
        }

        public bool TryReceive(out byte[] data, out int length)
        {
            if (_count > 0 && _occupied[_head] && _deliverAt[_head] <= _clockSeconds)
            {
                data = _slotBuffers[_head];
                length = _lengths[_head];
                _occupied[_head] = false;
                _lengths[_head] = 0;
                _head = (_head + 1) % _slotBuffers.Length;
                _count--;
                return true;
            }

            data = null;
            length = 0;
            return false;
        }

        public void Reset()
        {
            _head = 0;
            _tail = 0;
            _count = 0;
            _clockSeconds = 0.0;
            TotalBytesSent = 0;
            TotalPacketsSent = 0;
            TotalPacketsDropped = 0;
            Array.Clear(_occupied, 0, _occupied.Length);
            Array.Clear(_lengths, 0, _lengths.Length);
            Array.Clear(_deliverAt, 0, _deliverAt.Length);
        }

        public BandwidthTelemetryReport GetTelemetry()
        {
            return new BandwidthTelemetryReport(_clockSeconds, TotalBytesSent, TotalPacketsSent, TotalPacketsDropped);
        }
    }

    public static class CoopRemotePlayerInterpolationConstants
    {
        public const double DefaultInterpolationDelaySeconds = 0.100;
        public const double MinInterpolationDelaySeconds = 0.033;
        public const double MaxInterpolationDelaySeconds = 0.250;
        public const int DefaultBufferCapacity = 32;
        public const double MaxExtrapolationSeconds = 0.150;
        public const float TeleportSnapDistanceMeters = 8.0f;
    }

    public readonly struct TimedPlayerSnapshot
    {
        public uint Tick { get; }
        public double TimestampSeconds { get; }
        public PlayerSnapshotEntry Entry { get; }

        public TimedPlayerSnapshot(uint tick, double timestampSeconds, in PlayerSnapshotEntry entry)
        {
            Tick = tick;
            TimestampSeconds = timestampSeconds;
            Entry = entry;
        }
    }

    public readonly struct InterpolatedRemotePlayerState
    {
        public byte Slot { get; }
        public uint Tick { get; }
        public float Alpha01 { get; }
        public Vec3 Position { get; }
        public Vec3 HorizontalVelocity { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public PlayerSnapshotStance Stance { get; }
        public byte WeaponIndex { get; }
        public WeaponId ActiveWeaponId => CoopWeaponIndexMap.FromByte(WeaponIndex);
        public OverclockTier OverclockTier { get; }
        public PlayerSnapshotFlags Flags { get; }
        public bool IsExtrapolating { get; }
        public bool DidTeleportSnap { get; }

        public bool IsDowned => (Flags & PlayerSnapshotFlags.Downed) != 0;
        public bool IsDead => IsDowned && Stance == PlayerSnapshotStance.Airborne;
        public bool IsBleeding => (Flags & PlayerSnapshotFlags.Bleeding) != 0 && !IsDead;
        public bool IsFlashlightOn => (Flags & PlayerSnapshotFlags.Flashlight) != 0 && !IsDead;
        public bool IsAiming => (Flags & PlayerSnapshotFlags.Ads) != 0 && !IsDowned && !IsDead;
        public bool IsReloading => (Flags & PlayerSnapshotFlags.Reloading) != 0 && !IsDowned && !IsDead;
        public bool IsCrouching => !IsDowned && !IsDead && Stance == PlayerSnapshotStance.Crouching;
        public bool IsSprinting => !IsDowned && !IsDead && Stance == PlayerSnapshotStance.Sprinting;
        public bool IsGrounded => IsDowned || IsDead || Stance != PlayerSnapshotStance.Airborne;

        public InterpolatedRemotePlayerState(
            byte slot,
            uint tick,
            float alpha01,
            Vec3 position,
            Vec3 horizontalVelocity,
            float yawDeg,
            float pitchDeg,
            PlayerSnapshotStance stance,
            byte weaponIndex,
            OverclockTier overclockTier,
            PlayerSnapshotFlags flags,
            bool isExtrapolating,
            bool didTeleportSnap)
        {
            Slot = slot;
            Tick = tick;
            Alpha01 = alpha01;
            Position = position;
            HorizontalVelocity = horizontalVelocity;
            YawDeg = yawDeg;
            PitchDeg = pitchDeg;
            Stance = stance;
            WeaponIndex = weaponIndex;
            OverclockTier = overclockTier;
            Flags = flags;
            IsExtrapolating = isExtrapolating;
            DidTeleportSnap = didTeleportSnap;
        }
    }

    /// <summary>
    /// Zero-allocation ring buffer and interpolation/bounded-extrapolation sampler for remote player snapshots (S024).
    /// </summary>
    public sealed class CoopRemotePlayerInterpolationBuffer
    {
        private readonly TimedPlayerSnapshot[] _buffer;
        private double _interpolationDelaySeconds;
        private int _head;
        private int _count;

        public double InterpolationDelaySeconds
        {
            get => _interpolationDelaySeconds;
            set => _interpolationDelaySeconds = ClampDelay(value);
        }

        public int Count => _count;
        public int Capacity => _buffer.Length;
        public bool HasSnapshots => _count > 0;
        public uint LatestTick { get; private set; }
        public double LatestSnapshotTimeSeconds { get; private set; }
        public long TotalPushed { get; private set; }
        public long TotalRejectedOutOfOrder { get; private set; }
        public long TotalExtrapolationSamples { get; private set; }
        public long TotalTeleportSnaps { get; private set; }

        public CoopRemotePlayerInterpolationBuffer(
            int capacity = CoopRemotePlayerInterpolationConstants.DefaultBufferCapacity,
            double interpolationDelaySeconds = CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds)
        {
            int resolvedCapacity = capacity < 4 ? 4 : capacity;
            _buffer = new TimedPlayerSnapshot[resolvedCapacity];
            _interpolationDelaySeconds = ClampDelay(interpolationDelaySeconds);
        }

        public bool PushSnapshot(uint tick, in PlayerSnapshotEntry entry)
        {
            double timestamp = tick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
            return PushSnapshot(tick, timestamp, in entry);
        }

        public bool PushSnapshot(uint tick, double timestampSeconds, in PlayerSnapshotEntry entry)
        {
            if (tick == 0u ||
                double.IsNaN(timestampSeconds) ||
                double.IsInfinity(timestampSeconds) ||
                timestampSeconds < 0.0 ||
                (HasSnapshots && tick <= LatestTick))
            {
                TotalRejectedOutOfOrder++;
                return false;
            }

            if (_count == _buffer.Length)
            {
                _buffer[_head] = new TimedPlayerSnapshot(tick, timestampSeconds, in entry);
                _head = (_head + 1) % _buffer.Length;
            }
            else
            {
                int tail = (_head + _count) % _buffer.Length;
                _buffer[tail] = new TimedPlayerSnapshot(tick, timestampSeconds, in entry);
                _count++;
            }

            LatestTick = tick;
            LatestSnapshotTimeSeconds = timestampSeconds;
            TotalPushed++;
            return true;
        }

        public bool Sample(double renderTimeSeconds, out InterpolatedRemotePlayerState result)
        {
            if (!HasSnapshots || double.IsNaN(renderTimeSeconds) || double.IsInfinity(renderTimeSeconds))
            {
                result = default;
                return false;
            }

            double targetTime = renderTimeSeconds - _interpolationDelaySeconds;
            return SampleAtTargetTime(targetTime, renderTimeSeconds, out result);
        }

        public bool SampleAtTargetTime(
            double targetTimeSeconds,
            double rawRenderTimeSeconds,
            out InterpolatedRemotePlayerState result)
        {
            if (!HasSnapshots ||
                double.IsNaN(targetTimeSeconds) ||
                double.IsInfinity(targetTimeSeconds) ||
                double.IsNaN(rawRenderTimeSeconds) ||
                double.IsInfinity(rawRenderTimeSeconds))
            {
                result = default;
                return false;
            }

            if (_count == 1)
            {
                TimedPlayerSnapshot only = GetAt(0);
                result = new InterpolatedRemotePlayerState(
                    only.Entry.Slot,
                    only.Tick,
                    0f,
                    only.Entry.Position,
                    default,
                    only.Entry.YawDeg,
                    only.Entry.PitchDeg,
                    only.Entry.Stance,
                    only.Entry.WeaponIndex,
                    only.Entry.OverclockTier,
                    only.Entry.Flags,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            TimedPlayerSnapshot oldest = GetAt(0);
            if (targetTimeSeconds <= oldest.TimestampSeconds)
            {
                result = new InterpolatedRemotePlayerState(
                    oldest.Entry.Slot,
                    oldest.Tick,
                    0f,
                    oldest.Entry.Position,
                    default,
                    oldest.Entry.YawDeg,
                    oldest.Entry.PitchDeg,
                    oldest.Entry.Stance,
                    oldest.Entry.WeaponIndex,
                    oldest.Entry.OverclockTier,
                    oldest.Entry.Flags,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            TimedPlayerSnapshot newest = GetAt(_count - 1);
            if (targetTimeSeconds <= newest.TimestampSeconds)
            {
                TimedPlayerSnapshot s0 = oldest;
                TimedPlayerSnapshot s1 = GetAt(1);
                for (int i = 0; i < _count - 1; i++)
                {
                    TimedPlayerSnapshot a = GetAt(i);
                    TimedPlayerSnapshot b = GetAt(i + 1);
                    if (targetTimeSeconds <= b.TimestampSeconds || i == _count - 2)
                    {
                        s0 = a;
                        s1 = b;
                        break;
                    }
                }

                double span = s1.TimestampSeconds - s0.TimestampSeconds;
                float alpha = span > 1e-6
                    ? (float)Math.Max(0.0, Math.Min(1.0, (targetTimeSeconds - s0.TimestampSeconds) / span))
                    : 1f;

                Vec3 delta = s1.Entry.Position - s0.Entry.Position;
                float snapDist = CoopRemotePlayerInterpolationConstants.TeleportSnapDistanceMeters;
                if (delta.LengthSq > snapDist * snapDist)
                {
                    TotalTeleportSnaps++;
                    result = new InterpolatedRemotePlayerState(
                        s1.Entry.Slot,
                        s1.Tick,
                        1f,
                        s1.Entry.Position,
                        default,
                        s1.Entry.YawDeg,
                        s1.Entry.PitchDeg,
                        s1.Entry.Stance,
                        s1.Entry.WeaponIndex,
                        s1.Entry.OverclockTier,
                        s1.Entry.Flags,
                        isExtrapolating: false,
                        didTeleportSnap: true);
                    return true;
                }

                Vec3 interpPos = Vec3.Lerp(s0.Entry.Position, s1.Entry.Position, alpha);
                Vec3 horizVel = span > 1e-6
                    ? new Vec3(delta.X / (float)span, 0f, delta.Z / (float)span)
                    : default;
                float yawDeg = LerpAngleDeg(s0.Entry.YawDeg, s1.Entry.YawDeg, alpha);
                float pitchDeg = PlayerSnapshotEntry.ClampPitchDeg(
                    s0.Entry.PitchDeg + (s1.Entry.PitchDeg - s0.Entry.PitchDeg) * alpha);
                TimedPlayerSnapshot discrete = alpha >= 0.5f ? s1 : s0;

                result = new InterpolatedRemotePlayerState(
                    discrete.Entry.Slot,
                    discrete.Tick,
                    alpha,
                    interpPos,
                    horizVel,
                    yawDeg,
                    pitchDeg,
                    discrete.Entry.Stance,
                    discrete.Entry.WeaponIndex,
                    discrete.Entry.OverclockTier,
                    discrete.Entry.Flags,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            // Extrapolate beyond newest snapshot up to MaxExtrapolationSeconds.
            TotalExtrapolationSamples++;
            TimedPlayerSnapshot prev = GetAt(_count - 2);
            double extrapDt = targetTimeSeconds - newest.TimestampSeconds;
            double clampedExtrapDt = Math.Min(extrapDt, CoopRemotePlayerInterpolationConstants.MaxExtrapolationSeconds);
            double segSpan = newest.TimestampSeconds - prev.TimestampSeconds;
            Vec3 segDelta = newest.Entry.Position - prev.Entry.Position;
            float teleportDist = CoopRemotePlayerInterpolationConstants.TeleportSnapDistanceMeters;
            bool segExceededTeleport = segDelta.LengthSq > teleportDist * teleportDist;

            Vec3 extrapPos = newest.Entry.Position;
            Vec3 extrapHorizVel = default;
            if (!segExceededTeleport && segSpan > 1e-6)
            {
                float invSpan = (float)(1.0 / segSpan);
                Vec3 vel = new Vec3(segDelta.X * invSpan, segDelta.Y * invSpan, segDelta.Z * invSpan);
                extrapPos = newest.Entry.Position + vel * (float)clampedExtrapDt;
                if (extrapDt <= CoopRemotePlayerInterpolationConstants.MaxExtrapolationSeconds)
                    extrapHorizVel = new Vec3(vel.X, 0f, vel.Z);
            }

            result = new InterpolatedRemotePlayerState(
                newest.Entry.Slot,
                newest.Tick,
                1f,
                extrapPos,
                extrapHorizVel,
                newest.Entry.YawDeg,
                newest.Entry.PitchDeg,
                newest.Entry.Stance,
                newest.Entry.WeaponIndex,
                newest.Entry.OverclockTier,
                newest.Entry.Flags,
                isExtrapolating: true,
                didTeleportSnap: false);
            return true;
        }

        public static float LerpAngleDeg(float fromDeg, float toDeg, float t)
        {
            float clampedT = (float.IsNaN(t) || float.IsInfinity(t))
                ? 0f
                : (t < 0f ? 0f : (t > 1f ? 1f : t));
            float a = PlayerSnapshotEntry.WrapYawDeg(fromDeg);
            float b = PlayerSnapshotEntry.WrapYawDeg(toDeg);
            float diff = b - a;
            if (diff > 180f) diff -= 360f;
            else if (diff < -180f) diff += 360f;
            return PlayerSnapshotEntry.WrapYawDeg(a + diff * clampedT);
        }

        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
            LatestTick = 0u;
            LatestSnapshotTimeSeconds = 0.0;
            TotalPushed = 0L;
            TotalRejectedOutOfOrder = 0L;
            TotalExtrapolationSamples = 0L;
            TotalTeleportSnaps = 0L;
        }

        private TimedPlayerSnapshot GetAt(int logicalIndex)
        {
            return _buffer[(_head + logicalIndex) % _buffer.Length];
        }

        private static double ClampDelay(double delaySeconds)
        {
            if (double.IsNaN(delaySeconds) || double.IsInfinity(delaySeconds))
                return CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds;
            if (delaySeconds < CoopRemotePlayerInterpolationConstants.MinInterpolationDelaySeconds)
                return CoopRemotePlayerInterpolationConstants.MinInterpolationDelaySeconds;
            if (delaySeconds > CoopRemotePlayerInterpolationConstants.MaxInterpolationDelaySeconds)
                return CoopRemotePlayerInterpolationConstants.MaxInterpolationDelaySeconds;
            return delaySeconds;
        }
    }

    public static class CoopRemoteZombieInterpolationConstants
    {
        public const double DefaultInterpolationDelaySeconds = 0.100;
        public const double MinInterpolationDelaySeconds = 0.033;
        public const double MaxInterpolationDelaySeconds = 0.250;
        public const int DefaultBufferCapacity = 16;
        public const double MaxExtrapolationSeconds = 0.150;
        public const float TeleportSnapDistanceMeters = 8.0f;
        public const int PreWarmedPoolCapacity = CoopSnapshotCodec.MaxZombies;
        public const int MissingSnapshotDespawnGraceTicks = 9;
        public const double DeadCorpseHoldSeconds = 1.25;
    }

    public readonly struct TimedZombieSnapshot
    {
        public uint Tick { get; }
        public double TimestampSeconds { get; }
        public ZombieSnapshotEntry Entry { get; }

        public TimedZombieSnapshot(uint tick, double timestampSeconds, in ZombieSnapshotEntry entry)
        {
            Tick = tick;
            TimestampSeconds = timestampSeconds;
            Entry = entry;
        }
    }

    public readonly struct InterpolatedRemoteZombieState
    {
        public int EntityId { get; }
        public uint Tick { get; }
        public float Alpha01 { get; }
        public ZombieArchetype Archetype { get; }
        public Vec3 Position { get; }
        public float YawDeg { get; }
        public ZombieAnimState AnimState { get; }
        public byte DismemberMask { get; }
        public byte HealthRatioByte { get; }
        public float HealthRatio01 => HealthRatioByte / 255f;
        public bool IsDead => AnimState == ZombieAnimState.Dead || HealthRatioByte == 0;
        public bool CanConvertToCrawler => Archetype != ZombieArchetype.SignalHusk;
        public bool IsCrawler => !IsDead && (AnimState == ZombieAnimState.Crawl || (CanConvertToCrawler && DismemberFlags.HasAnyLeg(DismemberMask)));
        public bool IsHeadPopped => DismemberFlags.HasHead(DismemberMask);
        public bool IsExtrapolating { get; }
        public bool DidTeleportSnap { get; }

        public InterpolatedRemoteZombieState(
            int entityId,
            uint tick,
            float alpha01,
            ZombieArchetype archetype,
            Vec3 position,
            float yawDeg,
            ZombieAnimState animState,
            byte dismemberMask,
            byte healthRatioByte,
            bool isExtrapolating,
            bool didTeleportSnap)
        {
            EntityId = entityId;
            Tick = tick;
            Alpha01 = alpha01;
            Archetype = archetype;
            Position = position;
            YawDeg = yawDeg;
            AnimState = animState;
            DismemberMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            HealthRatioByte = healthRatioByte;
            IsExtrapolating = isExtrapolating;
            DidTeleportSnap = didTeleportSnap;
        }
    }

    /// <summary>
    /// Zero-allocation ring buffer and 100ms interpolation/bounded-extrapolation sampler for remote zombies (S025 WP-03).
    /// </summary>
    public sealed class CoopRemoteZombieInterpolationBuffer
    {
        private readonly TimedZombieSnapshot[] _buffer;
        private double _interpolationDelaySeconds;
        private int _head;
        private int _count;

        public double InterpolationDelaySeconds
        {
            get => _interpolationDelaySeconds;
            set => _interpolationDelaySeconds = ClampDelay(value);
        }

        public int Count => _count;
        public int Capacity => _buffer.Length;
        public bool HasSnapshots => _count > 0;
        public uint LatestTick { get; private set; }
        public double LatestSnapshotTimeSeconds { get; private set; }
        public long TotalPushed { get; private set; }
        public long TotalRejectedOutOfOrder { get; private set; }
        public long TotalExtrapolationSamples { get; private set; }
        public long TotalTeleportSnaps { get; private set; }

        public CoopRemoteZombieInterpolationBuffer(
            int capacity = CoopRemoteZombieInterpolationConstants.DefaultBufferCapacity,
            double interpolationDelaySeconds = CoopRemoteZombieInterpolationConstants.DefaultInterpolationDelaySeconds)
        {
            int resolvedCapacity = capacity < 4 ? 4 : capacity;
            _buffer = new TimedZombieSnapshot[resolvedCapacity];
            _interpolationDelaySeconds = ClampDelay(interpolationDelaySeconds);
        }

        public bool PushSnapshot(uint tick, in ZombieSnapshotEntry entry)
        {
            double timestamp = tick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
            return PushSnapshot(tick, timestamp, in entry);
        }

        public bool PushSnapshot(uint tick, double timestampSeconds, in ZombieSnapshotEntry entry)
        {
            if (tick == 0u ||
                double.IsNaN(timestampSeconds) ||
                double.IsInfinity(timestampSeconds) ||
                timestampSeconds < 0.0 ||
                (HasSnapshots && tick <= LatestTick))
            {
                TotalRejectedOutOfOrder++;
                return false;
            }

            if (_count == _buffer.Length)
            {
                _buffer[_head] = new TimedZombieSnapshot(tick, timestampSeconds, in entry);
                _head = (_head + 1) % _buffer.Length;
            }
            else
            {
                int tail = (_head + _count) % _buffer.Length;
                _buffer[tail] = new TimedZombieSnapshot(tick, timestampSeconds, in entry);
                _count++;
            }

            LatestTick = tick;
            LatestSnapshotTimeSeconds = timestampSeconds;
            TotalPushed++;
            return true;
        }

        public bool Sample(double renderTimeSeconds, out InterpolatedRemoteZombieState result)
        {
            if (!HasSnapshots || double.IsNaN(renderTimeSeconds) || double.IsInfinity(renderTimeSeconds))
            {
                result = default;
                return false;
            }

            double targetTime = renderTimeSeconds - _interpolationDelaySeconds;
            return SampleAtTargetTime(targetTime, out result);
        }

        public bool SampleAtTargetTime(double targetTimeSeconds, out InterpolatedRemoteZombieState result)
        {
            if (!HasSnapshots ||
                double.IsNaN(targetTimeSeconds) ||
                double.IsInfinity(targetTimeSeconds))
            {
                result = default;
                return false;
            }

            if (_count == 1)
            {
                TimedZombieSnapshot only = GetAt(0);
                result = new InterpolatedRemoteZombieState(
                    only.Entry.EntityId,
                    only.Tick,
                    0f,
                    only.Entry.Archetype,
                    only.Entry.Position,
                    only.Entry.YawDeg,
                    only.Entry.AnimState,
                    only.Entry.DismemberMask,
                    only.Entry.HealthRatioByte,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            TimedZombieSnapshot oldest = GetAt(0);
            if (targetTimeSeconds <= oldest.TimestampSeconds)
            {
                result = new InterpolatedRemoteZombieState(
                    oldest.Entry.EntityId,
                    oldest.Tick,
                    0f,
                    oldest.Entry.Archetype,
                    oldest.Entry.Position,
                    oldest.Entry.YawDeg,
                    oldest.Entry.AnimState,
                    oldest.Entry.DismemberMask,
                    oldest.Entry.HealthRatioByte,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            TimedZombieSnapshot newest = GetAt(_count - 1);
            if (targetTimeSeconds <= newest.TimestampSeconds)
            {
                TimedZombieSnapshot s0 = oldest;
                TimedZombieSnapshot s1 = GetAt(1);
                for (int i = 0; i < _count - 1; i++)
                {
                    TimedZombieSnapshot a = GetAt(i);
                    TimedZombieSnapshot b = GetAt(i + 1);
                    if (targetTimeSeconds <= b.TimestampSeconds || i == _count - 2)
                    {
                        s0 = a;
                        s1 = b;
                        break;
                    }
                }

                double span = s1.TimestampSeconds - s0.TimestampSeconds;
                float alpha = span > 1e-6
                    ? (float)Math.Max(0.0, Math.Min(1.0, (targetTimeSeconds - s0.TimestampSeconds) / span))
                    : 1f;

                byte monotonicMask = (byte)((s0.Entry.DismemberMask | s1.Entry.DismemberMask) & DismemberFlags.ValidMask);
                Vec3 delta = s1.Entry.Position - s0.Entry.Position;
                float snapDist = CoopRemoteZombieInterpolationConstants.TeleportSnapDistanceMeters;
                if (delta.LengthSq > snapDist * snapDist)
                {
                    TotalTeleportSnaps++;
                    result = new InterpolatedRemoteZombieState(
                        s1.Entry.EntityId,
                        s1.Tick,
                        1f,
                        s1.Entry.Archetype,
                        s1.Entry.Position,
                        s1.Entry.YawDeg,
                        s1.Entry.AnimState,
                        monotonicMask,
                        s1.Entry.HealthRatioByte,
                        isExtrapolating: false,
                        didTeleportSnap: true);
                    return true;
                }

                Vec3 interpPos = Vec3.Lerp(s0.Entry.Position, s1.Entry.Position, alpha);
                float yawDeg = CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(s0.Entry.YawDeg, s1.Entry.YawDeg, alpha);
                TimedZombieSnapshot discrete = alpha >= 0.5f ? s1 : s0;

                result = new InterpolatedRemoteZombieState(
                    discrete.Entry.EntityId,
                    discrete.Tick,
                    alpha,
                    discrete.Entry.Archetype,
                    interpPos,
                    yawDeg,
                    discrete.Entry.AnimState,
                    monotonicMask,
                    discrete.Entry.HealthRatioByte,
                    isExtrapolating: false,
                    didTeleportSnap: false);
                return true;
            }

            // Extrapolate beyond newest snapshot up to MaxExtrapolationSeconds (clamped at 150ms).
            TotalExtrapolationSamples++;
            TimedZombieSnapshot prev = GetAt(_count - 2);
            double extrapDt = targetTimeSeconds - newest.TimestampSeconds;
            double clampedExtrapDt = Math.Min(extrapDt, CoopRemoteZombieInterpolationConstants.MaxExtrapolationSeconds);
            double segSpan = newest.TimestampSeconds - prev.TimestampSeconds;
            Vec3 segDelta = newest.Entry.Position - prev.Entry.Position;
            float teleportDist = CoopRemoteZombieInterpolationConstants.TeleportSnapDistanceMeters;
            bool segExceededTeleport = segDelta.LengthSq > teleportDist * teleportDist;

            Vec3 extrapPos = newest.Entry.Position;
            if (!segExceededTeleport && segSpan > 1e-6 && !newest.Entry.IsDead)
            {
                float invSpan = (float)(1.0 / segSpan);
                Vec3 vel = new Vec3(segDelta.X * invSpan, segDelta.Y * invSpan, segDelta.Z * invSpan);
                extrapPos = newest.Entry.Position + vel * (float)clampedExtrapDt;
            }

            result = new InterpolatedRemoteZombieState(
                newest.Entry.EntityId,
                newest.Tick,
                1f,
                newest.Entry.Archetype,
                extrapPos,
                newest.Entry.YawDeg,
                newest.Entry.AnimState,
                newest.Entry.DismemberMask,
                newest.Entry.HealthRatioByte,
                isExtrapolating: true,
                didTeleportSnap: false);
            return true;
        }

        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
            LatestTick = 0u;
            LatestSnapshotTimeSeconds = 0.0;
            TotalPushed = 0L;
            TotalRejectedOutOfOrder = 0L;
            TotalExtrapolationSamples = 0L;
            TotalTeleportSnaps = 0L;
        }

        private TimedZombieSnapshot GetAt(int logicalIndex)
        {
            return _buffer[(_head + logicalIndex) % _buffer.Length];
        }

        private static double ClampDelay(double delaySeconds)
        {
            if (double.IsNaN(delaySeconds) || double.IsInfinity(delaySeconds))
                return CoopRemoteZombieInterpolationConstants.DefaultInterpolationDelaySeconds;
            if (delaySeconds < CoopRemoteZombieInterpolationConstants.MinInterpolationDelaySeconds)
                return CoopRemoteZombieInterpolationConstants.MinInterpolationDelaySeconds;
            if (delaySeconds > CoopRemoteZombieInterpolationConstants.MaxInterpolationDelaySeconds)
                return CoopRemoteZombieInterpolationConstants.MaxInterpolationDelaySeconds;
            return delaySeconds;
        }
    }

    /// <summary>
    /// Zero-allocation fixed-capacity (<=40) remote zombie puppet slot tracker (S025 WP-02).
    /// Uses pre-allocated flat arrays and a free-slot stack so spawn, sweep, and eviction incur 0 B GC.
    /// </summary>
    public sealed class CoopZombiePoolTracker
    {
        private struct SlotRecord
        {
            public bool InUse;
            public int EntityId;
            public uint LastSeenTick;
            public int MissingTicks;
            public bool IsDead;
        }

        private readonly SlotRecord[] _slots;
        private readonly int[] _freeStack;
        private readonly bool[] _seenThisSweep;
        private int _freeTop;

        public int Capacity => _slots.Length;
        public int ActiveCount { get; private set; }
        public int FreeCount => _freeTop;
        public long TotalAcquires { get; private set; }
        public long TotalRecycles { get; private set; }
        public long TotalEvictions { get; private set; }

        public CoopZombiePoolTracker(int capacity = CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity)
        {
            int resolved = capacity < 1 ? 1 : capacity;
            _slots = new SlotRecord[resolved];
            _freeStack = new int[resolved];
            _seenThisSweep = new bool[resolved];
            ResetAll();
        }

        public bool TryFindSlot(int entityId, out int slotIndex)
        {
            int normalizedId = entityId & 0xFFFF;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].InUse && _slots[i].EntityId == normalizedId)
                {
                    slotIndex = i;
                    return true;
                }
            }

            slotIndex = -1;
            return false;
        }

        public bool AcquireOrGetSlot(
            int entityId,
            uint serverTick,
            out int slotIndex,
            out bool isNewAssignment,
            out int evictedEntityId)
        {
            int normalizedId = entityId & 0xFFFF;
            evictedEntityId = 0;

            if (TryFindSlot(normalizedId, out slotIndex))
            {
                isNewAssignment = false;
                _slots[slotIndex].LastSeenTick = serverTick;
                _slots[slotIndex].MissingTicks = 0;
                if (slotIndex < _seenThisSweep.Length)
                    _seenThisSweep[slotIndex] = true;
                return true;
            }

            if (_freeTop > 0)
            {
                slotIndex = _freeStack[--_freeTop];
                ActiveCount++;
            }
            else
            {
                slotIndex = SelectEvictionVictimIndex();
                if (slotIndex < 0)
                {
                    isNewAssignment = false;
                    return false;
                }

                evictedEntityId = _slots[slotIndex].EntityId;
                TotalEvictions++;
            }

            _slots[slotIndex] = new SlotRecord
            {
                InUse = true,
                EntityId = normalizedId,
                LastSeenTick = serverTick,
                MissingTicks = 0,
                IsDead = false
            };
            _seenThisSweep[slotIndex] = true;
            isNewAssignment = true;
            TotalAcquires++;
            return true;
        }

        public void BeginSnapshotSweep()
        {
            Array.Clear(_seenThisSweep, 0, _seenThisSweep.Length);
        }

        public void MarkSlotSeen(int slotIndex, uint serverTick, bool isDead)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Length || !_slots[slotIndex].InUse)
                return;

            _seenThisSweep[slotIndex] = true;
            _slots[slotIndex].LastSeenTick = serverTick;
            _slots[slotIndex].MissingTicks = 0;
            _slots[slotIndex].IsDead = isDead;
        }

        public int CollectExpiredSlots(int missingGraceTicks, Span<int> expiredSlotIndicesOut)
        {
            int threshold = missingGraceTicks < 1 ? 1 : missingGraceTicks;
            int expiredCount = 0;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].InUse || _seenThisSweep[i])
                    continue;

                _slots[i].MissingTicks++;
                if (_slots[i].MissingTicks >= threshold && expiredCount < expiredSlotIndicesOut.Length)
                    expiredSlotIndicesOut[expiredCount++] = i;
            }

            return expiredCount;
        }

        public bool ReleaseSlot(int slotIndex, out int releasedEntityId)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Length || !_slots[slotIndex].InUse)
            {
                releasedEntityId = 0;
                return false;
            }

            releasedEntityId = _slots[slotIndex].EntityId;
            _slots[slotIndex] = default;
            _seenThisSweep[slotIndex] = false;
            _freeStack[_freeTop++] = slotIndex;
            if (ActiveCount > 0)
                ActiveCount--;
            TotalRecycles++;
            return true;
        }

        public bool ReleaseEntity(int entityId, out int releasedSlotIndex)
        {
            if (!TryFindSlot(entityId, out releasedSlotIndex))
                return false;

            return ReleaseSlot(releasedSlotIndex, out _);
        }

        public void ResetAll()
        {
            Array.Clear(_slots, 0, _slots.Length);
            Array.Clear(_seenThisSweep, 0, _seenThisSweep.Length);
            for (int i = 0; i < _freeStack.Length; i++)
                _freeStack[i] = _freeStack.Length - 1 - i;

            _freeTop = _freeStack.Length;
            ActiveCount = 0;
            TotalAcquires = 0L;
            TotalRecycles = 0L;
            TotalEvictions = 0L;
        }

        private int SelectEvictionVictimIndex()
        {
            int victim = -1;
            int bestMissing = -1;
            bool bestIsDead = false;
            uint oldestTick = uint.MaxValue;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].InUse)
                    continue;

                ref readonly SlotRecord rec = ref _slots[i];
                bool better = false;
                if (victim < 0)
                {
                    better = true;
                }
                else if (rec.MissingTicks != bestMissing)
                {
                    better = rec.MissingTicks > bestMissing;
                }
                else if (rec.IsDead != bestIsDead)
                {
                    better = rec.IsDead;
                }
                else if (rec.LastSeenTick < oldestTick)
                {
                    better = true;
                }

                if (better)
                {
                    victim = i;
                    bestMissing = rec.MissingTicks;
                    bestIsDead = rec.IsDead;
                    oldestTick = rec.LastSeenTick;
                }
            }

            return victim;
        }
    }
}
