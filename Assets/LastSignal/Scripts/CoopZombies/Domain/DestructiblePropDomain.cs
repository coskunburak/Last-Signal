using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum DestructiblePropArchetype : byte
    {
        LightFixture = 0,
        WoodenCrate = 1,
        GlassPane = 2,
        PressurizedExplosiveBarrel = 3
    }

    public enum DestructiblePropStage : byte
    {
        Intact = 0,
        DamagedOrIgnited = 1,
        Destroyed = 2
    }

    public readonly struct DestructiblePropStatePacket : IEquatable<DestructiblePropStatePacket>
    {
        public const int WireByteSize = 4;
        public const byte FlagExplosionDetonation = 1 << 0;
        public const byte FlagArcShortCircuit = 1 << 1;

        public readonly ushort PropNetId;
        public readonly byte Stage;
        public readonly byte Flags;

        public DestructiblePropStage StageEnum => (DestructiblePropStage)Stage;
        public bool IsExplosionDetonation => (Flags & FlagExplosionDetonation) != 0;
        public bool IsArcShortCircuit => (Flags & FlagArcShortCircuit) != 0;

        public DestructiblePropStatePacket(ushort propNetId, byte stage, byte flags)
        {
            PropNetId = propNetId;
            Stage = stage;
            Flags = flags;
        }

        public DestructiblePropStatePacket(
            ushort propNetId,
            DestructiblePropStage stage,
            bool isExplosionDetonation,
            bool isArcShortCircuit)
        {
            PropNetId = propNetId;
            Stage = (byte)stage;
            byte flags = 0;
            if (isExplosionDetonation) flags |= FlagExplosionDetonation;
            if (isArcShortCircuit) flags |= FlagArcShortCircuit;
            Flags = flags;
        }

        public bool Equals(DestructiblePropStatePacket other)
        {
            return PropNetId == other.PropNetId && Stage == other.Stage && Flags == other.Flags;
        }

        public override bool Equals(object obj) => obj is DestructiblePropStatePacket other && Equals(other);

        public override int GetHashCode()
        {
            return (PropNetId << 16) | (Stage << 8) | Flags;
        }

        public static bool operator ==(DestructiblePropStatePacket left, DestructiblePropStatePacket right) => left.Equals(right);
        public static bool operator !=(DestructiblePropStatePacket left, DestructiblePropStatePacket right) => !left.Equals(right);
    }

    public struct DestructiblePropState
    {
        public DestructiblePropArchetype Archetype;
        public float MaxHp;
        public float CurrentHp;
        public float DamagedThresholdHp;
        public DestructiblePropStage Stage;
        public float FuseDurationSec;
        public float FuseRemainingSec;
        public bool IsFuseActive;
        public bool WasArcShortCircuit;
        public bool WasExplosiveDetonation;

        public static DestructiblePropState Create(DestructiblePropArchetype archetype)
        {
            float maxHp;
            float damagedThreshold;
            float fuseSec;

            switch (archetype)
            {
                case DestructiblePropArchetype.LightFixture:
                    maxHp = 25f;
                    damagedThreshold = 15f;
                    fuseSec = 0f;
                    break;
                case DestructiblePropArchetype.WoodenCrate:
                    maxHp = 90f;
                    damagedThreshold = 45f;
                    fuseSec = 0f;
                    break;
                case DestructiblePropArchetype.GlassPane:
                    maxHp = 15f;
                    damagedThreshold = 0f;
                    fuseSec = 0f;
                    break;
                case DestructiblePropArchetype.PressurizedExplosiveBarrel:
                default:
                    maxHp = 80f;
                    damagedThreshold = 55f;
                    fuseSec = 1.80f;
                    break;
            }

            return new DestructiblePropState
            {
                Archetype = archetype,
                MaxHp = maxHp,
                CurrentHp = maxHp,
                DamagedThresholdHp = damagedThreshold,
                Stage = DestructiblePropStage.Intact,
                FuseDurationSec = fuseSec,
                FuseRemainingSec = fuseSec,
                IsFuseActive = false,
                WasArcShortCircuit = false,
                WasExplosiveDetonation = false
            };
        }

        public void Reset()
        {
            CurrentHp = MaxHp;
            Stage = DestructiblePropStage.Intact;
            FuseRemainingSec = FuseDurationSec;
            IsFuseActive = false;
            WasArcShortCircuit = false;
            WasExplosiveDetonation = false;
        }

        public void ApplyStructuralDamage(
            float damage,
            bool isEnergyArc,
            out bool stageChanged,
            out bool triggeredDetonation)
        {
            stageChanged = false;
            triggeredDetonation = false;

            if (Stage == DestructiblePropStage.Destroyed)
                return;

            if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)
            {
                if (!(Archetype == DestructiblePropArchetype.LightFixture && isEnergyArc))
                    return;
            }

            if (Archetype == DestructiblePropArchetype.LightFixture && isEnergyArc)
            {
                CurrentHp = 0f;
                Stage = DestructiblePropStage.Destroyed;
                WasArcShortCircuit = true;
                stageChanged = true;
                return;
            }

            CurrentHp = Math.Max(0f, CurrentHp - Math.Max(0f, damage));
            DestructiblePropStage prevStage = Stage;

            if (CurrentHp <= 0.0001f)
            {
                CurrentHp = 0f;
                Stage = DestructiblePropStage.Destroyed;
                IsFuseActive = false;
                FuseRemainingSec = 0f;
                if (Archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel)
                {
                    WasExplosiveDetonation = true;
                    triggeredDetonation = true;
                }
                stageChanged = prevStage != Stage;
                return;
            }

            if (Stage == DestructiblePropStage.Intact && CurrentHp <= DamagedThresholdHp)
            {
                Stage = DestructiblePropStage.DamagedOrIgnited;
                if (Archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel && FuseDurationSec > 0f)
                {
                    IsFuseActive = true;
                    FuseRemainingSec = FuseDurationSec;
                }
                stageChanged = prevStage != Stage;
            }
        }

        public bool StepFuse(float dt, out bool triggeredDetonation)
        {
            triggeredDetonation = false;
            if (!IsFuseActive || Stage != DestructiblePropStage.DamagedOrIgnited)
                return false;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return false;

            FuseRemainingSec -= dt;
            if (FuseRemainingSec > 0f)
                return false;

            FuseRemainingSec = 0f;
            IsFuseActive = false;
            CurrentHp = 0f;
            Stage = DestructiblePropStage.Destroyed;
            if (Archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel)
            {
                WasExplosiveDetonation = true;
                triggeredDetonation = true;
            }
            return true;
        }
    }

    public static class DestructiblePropDomain
    {
        public static int EncodePacket(in DestructiblePropStatePacket packet, Span<byte> dst)
        {
            if (dst.Length < DestructiblePropStatePacket.WireByteSize)
                return 0;

            dst[0] = (byte)(packet.PropNetId & 0xFF);
            dst[1] = (byte)((packet.PropNetId >> 8) & 0xFF);
            dst[2] = packet.Stage;
            dst[3] = packet.Flags;
            return DestructiblePropStatePacket.WireByteSize;
        }

        public static bool TryDecodePacket(ReadOnlySpan<byte> src, out DestructiblePropStatePacket packet)
        {
            if (src.Length < DestructiblePropStatePacket.WireByteSize)
            {
                packet = default;
                return false;
            }

            ushort netId = (ushort)(src[0] | (src[1] << 8));
            packet = new DestructiblePropStatePacket(netId, src[2], src[3]);
            return true;
        }
    }
}
