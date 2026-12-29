using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Weapon hold/combat families mapped onto Kevin Iglesias Human Soldier Animations 2.0.
    /// </summary>
    public enum CoopSoldierWeaponClass : byte
    {
        Unarmed = 0,
        Sidearm = 1,
        AssaultRifle = 2,
        Rifle = 3,
        Heavy = 4,
        Melee1H = 5
    }

    public enum CoopSoldierPosture : byte
    {
        Standing = 0,
        Crouching = 1,
        DownedProne = 2,
        Airborne = 3,
        Dead = 4
    }

    public enum CoopSoldierActionCue : byte
    {
        None = 0,
        FireHip = 1,
        FireAim = 2,
        Reload = 3,
        ThrowLethal = 4,
        ThrowDecoy = 5,
        QuickMelee = 6,
        WeaponSwap = 7,
        HitReact = 8,
        Death = 9
    }

    /// <summary>
    /// Canonical Animator parameter names shared by Pure C# domain, Runtime driver, and Editor authoring.
    /// </summary>
    public static class CoopPlayerAnimatorParams
    {
        public const string MoveX = "MoveX";
        public const string MoveY = "MoveY";
        public const string SpeedNormalized = "SpeedNormalized";
        public const string AimPitchNormalized = "AimPitchNormalized";

        public const string WeaponClass = "WeaponClass";
        public const string Posture = "Posture";
        public const string DamageVariant = "DamageVariant";
        public const string DeathVariant = "DeathVariant";

        public const string IsAiming = "IsAiming";
        public const string IsSprinting = "IsSprinting";
        public const string IsReloading = "IsReloading";
        public const string IsGrounded = "IsGrounded";
        public const string IsDowned = "IsDowned";
        public const string IsDead = "IsDead";
        public const string IsBleeding = "IsBleeding";
        public const string IsCrouching = "IsCrouching";
        public const string IsSliding = "IsSliding";

        public const string TrigFire = "TrigFire";
        public const string TrigReload = "TrigReload";
        public const string TrigThrowGrenade = "TrigThrowGrenade";
        public const string TrigQuickMelee = "TrigQuickMelee";
        public const string TrigWeaponSwap = "TrigWeaponSwap";
        public const string TrigHitReact = "TrigHitReact";
        public const string TrigDeath = "TrigDeath";
        public const string TrigRevive = "TrigRevive";
        public const string TrigJump = "TrigJump";

        // Full Human Soldier 3P suite parameters
        public const string Speed = "Speed";
        public const string Stance = "Stance";
        public const string IsProne = "IsProne";
        public const string IsRolling = "IsRolling";
        public const string IsWounded = "IsWounded";
        public const string IsRelaxedIdle = "IsRelaxedIdle";
        public const string VerticalVelocity = "VerticalVelocity";
        public const string WeaponType = "WeaponType";
        public const string TurnAngle = "TurnAngle";
        public const string FireVariant = "FireVariant";
        public const string MeleeVariant = "MeleeVariant";
        public const string ThrowVariant = "ThrowVariant";
        public const string DamageDir = "DamageDir";
        public const string EquipActionId = "EquipActionId";
        public const string MiscActionId = "MiscActionId";
        public const string SocialId = "SocialId";
        public const string TrigJumpInPlace = "TrigJumpInPlace";
        public const string TrigRoll = "TrigRoll";
        public const string TrigEquip = "TrigEquip";
        public const string TrigMisc = "TrigMisc";
        public const string TrigSocial = "TrigSocial";
        public const string TrigSocialFullBody = "TrigSocialFullBody";
        public const string TrigIdleBreak = "TrigIdleBreak";
    }

    /// <summary>
    /// Zero-GC immutable snapshot driving 1P shadow body and S024 3P remote soldier puppets.
    /// </summary>
    public readonly struct CoopPlayerAnimationState : IEquatable<CoopPlayerAnimationState>
    {
        public float MoveX { get; }
        public float MoveY { get; }
        public float SpeedNormalized { get; }
        public float AimPitchNormalized { get; }
        public CoopSoldierWeaponClass WeaponClass { get; }
        public CoopSoldierPosture Posture { get; }
        public bool IsAiming { get; }
        public bool IsSprinting { get; }
        public bool IsReloading { get; }
        public bool IsGrounded { get; }
        public bool IsDowned { get; }
        public bool IsDead { get; }
        public bool IsBleeding { get; }
        public bool IsSliding { get; }

        public bool IsCrouching => Posture == CoopSoldierPosture.Crouching;

        public CoopPlayerAnimationState(
            float moveX,
            float moveY,
            float speedNormalized,
            float aimPitchNormalized,
            CoopSoldierWeaponClass weaponClass,
            CoopSoldierPosture posture,
            bool isAiming,
            bool isSprinting,
            bool isReloading,
            bool isGrounded,
            bool isDowned,
            bool isDead,
            bool isBleeding,
            bool isSliding = false)
        {
            MoveX = ClampFinite(moveX, -1.5f, 1.5f);
            MoveY = ClampFinite(moveY, -1.5f, 1.5f);
            SpeedNormalized = ClampFinite(speedNormalized, 0f, 1.5f);
            AimPitchNormalized = ClampFinite(aimPitchNormalized, -1f, 1f);
            WeaponClass = weaponClass;
            Posture = posture;
            IsAiming = isAiming && !isDowned && !isDead;
            IsSprinting = isSprinting && !isDowned && !isDead && !isAiming;
            IsReloading = isReloading && !isDowned && !isDead;
            IsGrounded = isGrounded;
            IsDowned = isDowned;
            IsDead = isDead;
            IsBleeding = isBleeding && !isDead;
            IsSliding = isSliding && !isDowned && !isDead;
        }

        public bool Equals(CoopPlayerAnimationState other)
        {
            return MoveX.Equals(other.MoveX)
                && MoveY.Equals(other.MoveY)
                && SpeedNormalized.Equals(other.SpeedNormalized)
                && AimPitchNormalized.Equals(other.AimPitchNormalized)
                && WeaponClass == other.WeaponClass
                && Posture == other.Posture
                && IsAiming == other.IsAiming
                && IsSprinting == other.IsSprinting
                && IsReloading == other.IsReloading
                && IsGrounded == other.IsGrounded
                && IsDowned == other.IsDowned
                && IsDead == other.IsDead
                && IsBleeding == other.IsBleeding
                && IsSliding == other.IsSliding;
        }

        public override bool Equals(object obj) => obj is CoopPlayerAnimationState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MoveX.GetHashCode();
                hash = (hash * 397) ^ MoveY.GetHashCode();
                hash = (hash * 397) ^ SpeedNormalized.GetHashCode();
                hash = (hash * 397) ^ AimPitchNormalized.GetHashCode();
                hash = (hash * 397) ^ ((int)WeaponClass);
                hash = (hash * 397) ^ ((int)Posture);
                hash = (hash * 397) ^ IsAiming.GetHashCode();
                hash = (hash * 397) ^ IsSprinting.GetHashCode();
                hash = (hash * 397) ^ IsReloading.GetHashCode();
                hash = (hash * 397) ^ IsGrounded.GetHashCode();
                hash = (hash * 397) ^ IsDowned.GetHashCode();
                hash = (hash * 397) ^ IsDead.GetHashCode();
                hash = (hash * 397) ^ IsBleeding.GetHashCode();
                hash = (hash * 397) ^ IsSliding.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(CoopPlayerAnimationState left, CoopPlayerAnimationState right) => left.Equals(right);
        public static bool operator !=(CoopPlayerAnimationState left, CoopPlayerAnimationState right) => !left.Equals(right);

        private static float ClampFinite(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v))
                return 0f;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    /// <summary>
    /// Deterministic pure C# mapper converting Last Signal weapons, world velocity, and survival posture
    /// into Human Soldier Animations 2.0 locomotion &amp; upper-body combat states.
    /// </summary>
    public static class CoopPlayerAnimationMapper
    {
        public const float DefaultReferenceRunSpeedMps = 5.4f;
        public const float DefaultMaxAimPitchDegrees = 82f;
        private const float DegToRad = (float)(Math.PI / 180.0);

        public static CoopSoldierWeaponClass ResolveWeaponClass(WeaponId weaponId)
        {
            return ResolveWeaponClass(weaponId.Value);
        }

        public static CoopSoldierWeaponClass ResolveWeaponClass(string weaponIdValue)
        {
            if (string.IsNullOrWhiteSpace(weaponIdValue))
                return CoopSoldierWeaponClass.Unarmed;

            string id = weaponIdValue.Trim();
            if (string.Equals(id, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_glock19", StringComparison.OrdinalIgnoreCase))
            {
                return CoopSoldierWeaponClass.Sidearm;
            }

            if (string.Equals(id, "wpn_ar556_carbine", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_compact_45", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_mp5_smg", StringComparison.OrdinalIgnoreCase))
            {
                return CoopSoldierWeaponClass.AssaultRifle;
            }

            if (string.Equals(id, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_spas12", StringComparison.OrdinalIgnoreCase))
            {
                return CoopSoldierWeaponClass.Rifle;
            }

            if (string.Equals(id, "wpn_acoustic_pulse", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_rpg_launcher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "wpn_bazooka", StringComparison.OrdinalIgnoreCase))
            {
                return CoopSoldierWeaponClass.Heavy;
            }

            if (string.Equals(id, "wpn_crowbar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "melee_crowbar", StringComparison.OrdinalIgnoreCase))
            {
                return CoopSoldierWeaponClass.Melee1H;
            }

            return CoopSoldierWeaponClass.Rifle;
        }

        public static CoopSoldierPosture ResolvePosture(
            bool isDead,
            bool isDowned,
            bool isGrounded,
            bool isCrouching)
        {
            if (isDead)
                return CoopSoldierPosture.Dead;
            if (isDowned)
                return CoopSoldierPosture.DownedProne;
            if (!isGrounded)
                return CoopSoldierPosture.Airborne;
            if (isCrouching)
                return CoopSoldierPosture.Crouching;
            return CoopSoldierPosture.Standing;
        }

        public static float NormalizeAimPitch(float pitchDeg, float maxPitchDeg = DefaultMaxAimPitchDegrees)
        {
            if (float.IsNaN(pitchDeg) || float.IsInfinity(pitchDeg))
                return 0f;
            float safeMax = (float.IsNaN(maxPitchDeg) || float.IsInfinity(maxPitchDeg) || maxPitchDeg <= 1f)
                ? DefaultMaxAimPitchDegrees
                : maxPitchDeg;
            float norm = pitchDeg / safeMax;
            if (norm < -1f) return -1f;
            if (norm > 1f) return 1f;
            return norm;
        }

        public static void ComputeLocalLocomotionAxes(
            in Vec3 worldHorizontalVelocity,
            float yawDeg,
            float referenceRunSpeedMps,
            out float moveX,
            out float moveY,
            out float speedNormalized)
        {
            float vx = (float.IsNaN(worldHorizontalVelocity.X) || float.IsInfinity(worldHorizontalVelocity.X))
                ? 0f
                : worldHorizontalVelocity.X;
            float vz = (float.IsNaN(worldHorizontalVelocity.Z) || float.IsInfinity(worldHorizontalVelocity.Z))
                ? 0f
                : worldHorizontalVelocity.Z;

            float safeRefSpeed = (float.IsNaN(referenceRunSpeedMps) || float.IsInfinity(referenceRunSpeedMps) || referenceRunSpeedMps <= 0.1f)
                ? DefaultReferenceRunSpeedMps
                : referenceRunSpeedMps;

            float safeYaw = (float.IsNaN(yawDeg) || float.IsInfinity(yawDeg)) ? 0f : yawDeg;
            float rad = safeYaw * DegToRad;
            float sinYaw = (float)Math.Sin(rad);
            float cosYaw = (float)Math.Cos(rad);

            // Unity Y-up left-handed basis: forward = (sin(yaw), cos(yaw)), right = (cos(yaw), -sin(yaw)).
            float localRight = vx * cosYaw - vz * sinYaw;
            float localForward = vx * sinYaw + vz * cosYaw;

            moveX = ClampAxis(localRight / safeRefSpeed, -1.5f, 1.5f);
            moveY = ClampAxis(localForward / safeRefSpeed, -1.5f, 1.5f);
            float mag = (float)Math.Sqrt(moveX * moveX + moveY * moveY);
            speedNormalized = mag > 1.5f ? 1.5f : mag;
        }

        public static CoopPlayerAnimationState BuildState(
            in Vec3 worldHorizontalVelocity,
            float yawDeg,
            float pitchDeg,
            WeaponId activeWeaponId,
            bool isAiming,
            bool isSprinting,
            bool isReloading,
            bool isGrounded,
            bool isDowned,
            bool isDead,
            bool isBleeding,
            bool isCrouching = false,
            float referenceRunSpeedMps = DefaultReferenceRunSpeedMps,
            bool isSliding = false)
        {
            ComputeLocalLocomotionAxes(
                in worldHorizontalVelocity,
                yawDeg,
                referenceRunSpeedMps,
                out float moveX,
                out float moveY,
                out float speedNorm);

            CoopSoldierPosture posture = ResolvePosture(isDead, isDowned, isGrounded, isCrouching);
            CoopSoldierWeaponClass weaponClass = ResolveWeaponClass(activeWeaponId);
            float pitchNorm = NormalizeAimPitch(pitchDeg);

            return new CoopPlayerAnimationState(
                moveX,
                moveY,
                speedNorm,
                pitchNorm,
                weaponClass,
                posture,
                isAiming,
                isSprinting,
                isReloading,
                isGrounded,
                isDowned,
                isDead,
                isBleeding,
                isSliding);
        }

        private static float ClampAxis(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v))
                return 0f;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
