using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum SoldierStanceKind : byte
    {
        Standing = 0,
        Crouching = 1,
        Prone = 2,
        Sliding = 3,
        Rolling = 4,
        Airborne = 5,
        Downed = 6,
        Dead = 7
    }

    public enum SoldierWeaponType : byte
    {
        Unarmed = 0,
        Sidearm = 1,
        SidearmAlt = 2,
        DualSidearm = 3,
        AssaultRifle = 4,
        Rifle = 5,
        Heavy = 6,
        Melee1H = 7,
        Melee2H = 8,
        Polearm = 9
    }

    public enum SocialEmoteId : byte
    {
        None = 0,
        SaluteUnarmed = 1,
        SaluteAssaultRifle = 2,
        SaluteRifle = 3,
        SaluteHeavy = 4
    }

    public enum SoldierActionKind : byte
    {
        None = 0,
        Fire = 1,
        Reload = 2,
        Melee = 3,
        ThrowGrenade = 4,
        Roll = 5,
        Jump = 6,
        HitReact = 7,
        Death = 8,
        Revive = 9,
        Equip = 10,
        Misc = 11,
        Social = 12,
        IdleBreak = 13
    }

    public static class PronePostureDomain
    {
        public const float ProneColliderHeight = 0.72f;
        public const float ProneEyeHeightMeters = 0.56f;
        public const float ProneSafeNearClipPlane = 0.06f;
        public const float ProneMoveSpeedMultiplier = 0.36f;
        public const float ProneMinSlopeClearanceMeters = 0.42f;
        public const float ProneMaxPitchDegrees = 25f;

        public static bool CanEnterProne(bool isDowned, bool isDead, bool isGrounded, bool isSliding, bool isRolling)
        {
            return !isDowned && !isDead && isGrounded && !isSliding && !isRolling;
        }

        public static SoldierStanceKind ResolveExitTarget(bool hasStandingHeadroom, bool hasCrouchHeadroom)
        {
            if (hasStandingHeadroom)
                return SoldierStanceKind.Standing;
            if (hasCrouchHeadroom)
                return SoldierStanceKind.Crouching;
            return SoldierStanceKind.Prone;
        }

        public static float ComputeSafeProneEyeHeight(float baseEyeHeightMeters, float groundDistanceBelowEyeMeters)
        {
            float safeBase = float.IsNaN(baseEyeHeightMeters) || float.IsInfinity(baseEyeHeightMeters)
                ? ProneEyeHeightMeters
                : Math.Max(ProneEyeHeightMeters, baseEyeHeightMeters);

            if (float.IsNaN(groundDistanceBelowEyeMeters) || float.IsInfinity(groundDistanceBelowEyeMeters) || groundDistanceBelowEyeMeters <= 0f)
                return safeBase;

            if (groundDistanceBelowEyeMeters < ProneMinSlopeClearanceMeters)
                return safeBase + (ProneMinSlopeClearanceMeters - groundDistanceBelowEyeMeters);

            return safeBase;
        }
    }

    public readonly struct TacticalRollSnapshot
    {
        public readonly bool IsRolling;
        public readonly float Progress01;
        public readonly float SpeedMultiplier;
        public readonly float CameraEyeDipOffsetMeters;
        public readonly float CameraTiltRollDegrees;

        public TacticalRollSnapshot(
            bool isRolling,
            float progress01,
            float speedMultiplier,
            float cameraEyeDipOffsetMeters,
            float cameraTiltRollDegrees)
        {
            IsRolling = isRolling;
            Progress01 = progress01;
            SpeedMultiplier = speedMultiplier;
            CameraEyeDipOffsetMeters = cameraEyeDipOffsetMeters;
            CameraTiltRollDegrees = cameraTiltRollDegrees;
        }
    }

    /// <summary>
    /// Deterministic tactical dodge/roll state machine.
    /// Produces full 3P roll animation state while keeping 1P camera strictly comfortable
    /// (smooth downward eye dip + bounded lateral tilt <= 12 deg; NEVER a 360 deg spin).
    /// </summary>
    public sealed class TacticalRollDomain
    {
        public const float RollStaminaCost = 22f;
        public const float RollDurationSeconds = 0.62f;
        public const float RollCooldownSeconds = 1.15f;
        public const float MaxCameraDipMeters = 0.58f;
        public const float MaxCameraTiltRollDegrees = 12f;
        public const float InitialSpeedMultiplier = 1.45f;
        public const float EndSpeedMultiplier = 0.85f;

        private float _elapsed;
        private float _cooldownRemaining;
        private float _lateralTiltSign = 1f;

        public bool IsRolling { get; private set; }
        public float CooldownRemaining => _cooldownRemaining;
        public float ElapsedSeconds => _elapsed;

        public bool TryStartRoll(bool isGrounded, bool isDowned, bool isDead, bool isSliding, float lateralDirSign)
        {
            if (IsRolling || !isGrounded || isDowned || isDead || isSliding || _cooldownRemaining > 0f)
                return false;

            IsRolling = true;
            _elapsed = 0f;
            if (Math.Abs(lateralDirSign) > 0.1f)
                _lateralTiltSign = lateralDirSign > 0f ? -1f : 1f;
            else
                _lateralTiltSign = 1f;
            return true;
        }

        public void CancelRoll()
        {
            if (!IsRolling)
                return;

            IsRolling = false;
            _elapsed = 0f;
            _cooldownRemaining = RollCooldownSeconds;
        }

        public TacticalRollSnapshot Step(float dt)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;

            if (_cooldownRemaining > 0f)
                _cooldownRemaining = Math.Max(0f, _cooldownRemaining - safeDt);

            if (!IsRolling)
                return new TacticalRollSnapshot(false, 0f, 1f, 0f, 0f);

            _elapsed += safeDt;
            if (_elapsed >= RollDurationSeconds)
            {
                IsRolling = false;
                _elapsed = 0f;
                _cooldownRemaining = RollCooldownSeconds;
                return new TacticalRollSnapshot(false, 1f, 1f, 0f, 0f);
            }

            float p = Math.Max(0f, Math.Min(1f, _elapsed / RollDurationSeconds));
            float arc = (float)Math.Sin(Math.PI * p);
            float speedMult = InitialSpeedMultiplier + (EndSpeedMultiplier - InitialSpeedMultiplier) * p;
            float eyeDip = MaxCameraDipMeters * arc;
            float tiltDeg = Math.Max(-MaxCameraTiltRollDegrees, Math.Min(MaxCameraTiltRollDegrees, _lateralTiltSign * MaxCameraTiltRollDegrees * arc));

            return new TacticalRollSnapshot(true, p, speedMult, eyeDip, tiltDeg);
        }

        public void Reset()
        {
            IsRolling = false;
            _elapsed = 0f;
            _cooldownRemaining = 0f;
            _lateralTiltSign = 1f;
        }
    }

    public sealed class TurnInPlaceDomain
    {
        public const float TriggerAngleDegrees = 45f;
        public const float MaxVisualYawLagDegrees = 90f;
        public const float BodyFollowRateDegPerSec = 240f;
        public const float StationarySpeedThreshold = 0.12f;

        private float _bodyYawDeg;
        private bool _initialized;
        private int _activeTurnDir;

        public float VisualYawLagDegrees { get; private set; }
        public float TurnAngleParamDegrees { get; private set; }
        public int ActiveTurnDirection => _activeTurnDir;

        public void Reset(float cameraYawDeg)
        {
            _bodyYawDeg = NormalizeAngle(cameraYawDeg);
            _initialized = true;
            _activeTurnDir = 0;
            VisualYawLagDegrees = 0f;
            TurnAngleParamDegrees = 0f;
        }

        public void Step(float cameraYawDeg, float horizontalSpeedMps, bool canTurnInPlace, float dt)
        {
            float safeCamYaw = NormalizeAngle(cameraYawDeg);
            if (!_initialized)
            {
                Reset(safeCamYaw);
                return;
            }

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            bool isMoving = horizontalSpeedMps > StationarySpeedThreshold;

            if (isMoving || !canTurnInPlace)
            {
                _bodyYawDeg = MoveTowardsAngle(_bodyYawDeg, safeCamYaw, 720f * safeDt);
                _activeTurnDir = 0;
                VisualYawLagDegrees = DeltaAngle(safeCamYaw, _bodyYawDeg);
                TurnAngleParamDegrees = 0f;
                return;
            }

            float lag = DeltaAngle(safeCamYaw, _bodyYawDeg);
            if (Math.Abs(lag) > MaxVisualYawLagDegrees)
            {
                _bodyYawDeg = NormalizeAngle(safeCamYaw + Math.Sign(lag) * MaxVisualYawLagDegrees);
                lag = DeltaAngle(safeCamYaw, _bodyYawDeg);
            }

            if (_activeTurnDir == 0 && Math.Abs(lag) >= TriggerAngleDegrees)
            {
                // lag < 0 means body is left of camera -> player turned right (+1)
                _activeTurnDir = lag < 0f ? 1 : -1;
            }

            if (_activeTurnDir != 0)
            {
                _bodyYawDeg = MoveTowardsAngle(_bodyYawDeg, safeCamYaw, BodyFollowRateDegPerSec * safeDt);
                lag = DeltaAngle(safeCamYaw, _bodyYawDeg);
                if (Math.Abs(lag) <= 3f)
                {
                    _bodyYawDeg = safeCamYaw;
                    lag = 0f;
                    _activeTurnDir = 0;
                }
            }

            VisualYawLagDegrees = lag;
            TurnAngleParamDegrees = _activeTurnDir != 0 ? (_activeTurnDir > 0 ? 60f : -60f) : 0f;
        }

        public static float DeltaAngle(float fromDeg, float toDeg)
        {
            float diff = (toDeg - fromDeg) % 360f;
            if (diff > 180f) diff -= 360f;
            if (diff < -180f) diff += 360f;
            return diff;
        }

        public static float NormalizeAngle(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg))
                return 0f;
            float r = deg % 360f;
            return r < 0f ? r + 360f : r;
        }

        private static float MoveTowardsAngle(float current, float target, float maxDelta)
        {
            float delta = DeltaAngle(current, target);
            if (Math.Abs(delta) <= maxDelta)
                return target;
            return NormalizeAngle(current + Math.Sign(delta) * maxDelta);
        }
    }

    public sealed class CoyoteJumpDomain
    {
        public const float CoyoteTimeSeconds = 0.12f;
        public const float JumpBufferSeconds = 0.10f;
        public const float InPlaceJumpSpeedThreshold = 0.15f;
        public const float HardLandVelocityThreshold = -6.0f;

        private float _timeSinceGrounded = 10f;
        private float _jumpBufferRemaining;

        public bool CanCoyoteJump => _timeSinceGrounded <= CoyoteTimeSeconds;

        public void Reset()
        {
            _timeSinceGrounded = 0f;
            _jumpBufferRemaining = 0f;
        }

        public void Step(float dt, bool isGrounded, bool jumpPressedThisFrame)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            if (isGrounded)
                _timeSinceGrounded = 0f;
            else
                _timeSinceGrounded += safeDt;

            if (jumpPressedThisFrame)
                _jumpBufferRemaining = JumpBufferSeconds;
            else if (_jumpBufferRemaining > 0f)
                _jumpBufferRemaining = Math.Max(0f, _jumpBufferRemaining - safeDt);
        }

        public bool TryConsumeJump(bool isGrounded, float horizontalSpeedMps, out bool isInPlaceHop)
        {
            isInPlaceHop = horizontalSpeedMps < InPlaceJumpSpeedThreshold;
            if (_jumpBufferRemaining <= 0f)
                return false;

            if (!isGrounded && _timeSinceGrounded > CoyoteTimeSeconds)
                return false;

            _jumpBufferRemaining = 0f;
            _timeSinceGrounded = CoyoteTimeSeconds + 0.01f;
            return true;
        }
    }

    public sealed class IdleVariationDomain
    {
        public const float IdleBreakDelaySeconds = 6.5f;
        public const float IdleBreakRepeatSeconds = 10.0f;
        public const float RelaxedTransitionDelaySeconds = 14.0f;

        private float _stationaryCalmSeconds;
        private float _nextBreakTime = IdleBreakDelaySeconds;

        public bool IsRelaxedIdle { get; private set; }

        public void Reset()
        {
            _stationaryCalmSeconds = 0f;
            _nextBreakTime = IdleBreakDelaySeconds;
            IsRelaxedIdle = false;
        }

        public bool Step(float dt, bool isStationaryCalm, bool forceRelaxedIntermission)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            if (!isStationaryCalm)
            {
                _stationaryCalmSeconds = 0f;
                _nextBreakTime = IdleBreakDelaySeconds;
                IsRelaxedIdle = forceRelaxedIntermission;
                return false;
            }

            _stationaryCalmSeconds += safeDt;
            IsRelaxedIdle = forceRelaxedIntermission || _stationaryCalmSeconds >= RelaxedTransitionDelaySeconds;

            if (_stationaryCalmSeconds >= _nextBreakTime)
            {
                _nextBreakTime = _stationaryCalmSeconds + IdleBreakRepeatSeconds;
                return true;
            }

            return false;
        }
    }

    public static class SoldierCombatVariantDomain
    {
        public static SoldierWeaponType ResolveWeaponType(string weaponIdValue, OverclockTier tier = OverclockTier.Tier0)
        {
            if (string.IsNullOrWhiteSpace(weaponIdValue))
                return SoldierWeaponType.Unarmed;

            string id = weaponIdValue.Trim();
            if (string.Equals(id, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_glock19", StringComparison.OrdinalIgnoreCase))
            {
                return tier >= OverclockTier.Tier2 ? SoldierWeaponType.DualSidearm : SoldierWeaponType.Sidearm;
            }

            if (string.Equals(id, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase))
                return SoldierWeaponType.SidearmAlt;

            if (string.Equals(id, "wpn_ar556_carbine", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_compact_45", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_mp5_smg", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.AssaultRifle;
            }

            if (string.Equals(id, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_spas12", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.Rifle;
            }

            if (string.Equals(id, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase))
                return tier >= OverclockTier.Tier2 ? SoldierWeaponType.Heavy : SoldierWeaponType.Rifle;

            if (string.Equals(id, "wpn_acoustic_pulse", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_rpg_launcher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_bazooka", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.Heavy;
            }

            if (string.Equals(id, "wpn_crowbar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_crowbar_melee", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "melee_crowbar", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.Melee1H;
            }

            if (string.Equals(id, "melee_2h", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_sledge", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.Melee2H;
            }

            if (string.Equals(id, "melee_polearm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_spear", StringComparison.OrdinalIgnoreCase))
            {
                return SoldierWeaponType.Polearm;
            }

            return SoldierWeaponType.Rifle;
        }

        public static byte ResolveFireVariant(ref byte fireCycleCounter)
        {
            byte current = (byte)(fireCycleCounter % 3);
            fireCycleCounter = (byte)((current + 1) % 3);
            return current;
        }

        public static byte ResolveMeleeVariant(
            SoldierWeaponType weaponType,
            bool isSprinting,
            bool isMultiTargetShove,
            ref byte oneHandedComboToggle)
        {
            if (isMultiTargetShove)
                return 4; // AttackShield01

            if (isSprinting && (weaponType == SoldierWeaponType.Rifle || weaponType == SoldierWeaponType.Heavy || weaponType == SoldierWeaponType.Polearm))
                return 3; // AttackPolearm01

            if (weaponType == SoldierWeaponType.AssaultRifle ||
                weaponType == SoldierWeaponType.Rifle ||
                weaponType == SoldierWeaponType.Heavy ||
                weaponType == SoldierWeaponType.Melee2H)
            {
                return 2; // Attack2H01
            }

            if (weaponType == SoldierWeaponType.Polearm)
                return 3; // AttackPolearm01

            byte v = (byte)(oneHandedComboToggle & 1);
            oneHandedComboToggle = (byte)(1 - v);
            return v; // 0 = Attack1H01_R, 1 = Attack1H01_L
        }

        public static byte ResolveThrowVariant(bool isLethal, bool isMolotov, bool isCrouching)
        {
            if (isLethal)
                return isMolotov ? (byte)1 : (byte)0; // 0=ThrowGrenade01_R, 1=ThrowGrenade02_R

            return isCrouching ? (byte)3 : (byte)2; // 2=ThrowGrenade01_L, 3=ThrowGrenade02_L
        }

        public static byte ResolveDamageReactionDir(DamageDirectionSector sector, bool isArmorBreak, bool isLightGlance)
        {
            if (isArmorBreak)
                return 5; // Damage05
            if (isLightGlance)
                return 0; // CombatDamage01

            switch (sector)
            {
                case DamageDirectionSector.Front: return 1; // Damage01
                case DamageDirectionSector.Rear: return 2;  // Damage02
                case DamageDirectionSector.Left: return 3;  // Damage03
                case DamageDirectionSector.Right: return 4; // Damage04
                default: return 1;
            }
        }

        public static byte ResolveDeathVariant(DamageDirectionSector sector, uint seed)
        {
            switch (sector)
            {
                case DamageDirectionSector.Front: return (byte)(seed % 2 == 0 ? 0 : 4);
                case DamageDirectionSector.Rear: return 1;
                case DamageDirectionSector.Left: return 2;
                case DamageDirectionSector.Right: return 3;
                default: return (byte)(seed % 5);
            }
        }

        public static SocialEmoteId ResolveAutoSalute(SoldierWeaponType weaponType)
        {
            switch (weaponType)
            {
                case SoldierWeaponType.AssaultRifle: return SocialEmoteId.SaluteAssaultRifle;
                case SoldierWeaponType.Rifle: return SocialEmoteId.SaluteRifle;
                case SoldierWeaponType.Heavy: return SocialEmoteId.SaluteHeavy;
                default: return SocialEmoteId.SaluteUnarmed;
            }
        }

        /// <summary>
        /// EquipActionId mapping (1..12):
        /// 1=SheatheBack_R, 2=SheatheBack_L, 3=SheatheBack_Both,
        /// 4=UnsheatheBack_R, 5=UnsheatheBack_L, 6=UnsheatheBack_Both,
        /// 7=SheatheHips_R, 8=SheatheHips_L, 9=SheatheHips_Both,
        /// 10=UnsheatheHips_R, 11=UnsheatheHips_L, 12=UnsheatheHips_Both.
        /// </summary>
        public static void ResolveEquipActionIds(
            SoldierWeaponType fromWeapon,
            SoldierWeaponType toWeapon,
            out byte sheatheActionId,
            out byte unsheatheActionId)
        {
            sheatheActionId = ResolveSheatheId(fromWeapon);
            unsheatheActionId = ResolveUnsheatheId(toWeapon);
        }

        public static byte ResolveSheatheId(SoldierWeaponType weaponType)
        {
            switch (weaponType)
            {
                case SoldierWeaponType.Unarmed: return 0;
                case SoldierWeaponType.Sidearm:
                case SoldierWeaponType.SidearmAlt:
                case SoldierWeaponType.Melee1H: return 7; // SheatheHips_R
                case SoldierWeaponType.DualSidearm: return 9; // SheatheHips_Both
                case SoldierWeaponType.Heavy: return 2; // SheatheBack_L
                case SoldierWeaponType.Melee2H:
                case SoldierWeaponType.Polearm: return 3; // SheatheBack_Both
                default: return 1; // SheatheBack_R (AR / Rifle)
            }
        }

        public static byte ResolveUnsheatheId(SoldierWeaponType weaponType)
        {
            switch (weaponType)
            {
                case SoldierWeaponType.Unarmed: return 0;
                case SoldierWeaponType.Sidearm:
                case SoldierWeaponType.SidearmAlt:
                case SoldierWeaponType.Melee1H: return 10; // UnsheatheHips_R
                case SoldierWeaponType.DualSidearm: return 12; // UnsheatheHips_Both
                case SoldierWeaponType.Heavy: return 5; // UnsheatheBack_L
                case SoldierWeaponType.Melee2H:
                case SoldierWeaponType.Polearm: return 6; // UnsheatheBack_Both
                default: return 4; // UnsheatheBack_R (AR / Rifle)
            }
        }
    }
}
