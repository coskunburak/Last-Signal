using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopPlayerAnimationDomainTests
    {
        private const string ExpectedChecksum = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";

        [Test]
        public void WeaponIdMapping_CoversAll7BaseWeaponsAndFutureHeavy()
        {
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_m9_9mm")),
                Is.EqualTo(CoopSoldierWeaponClass.Sidearm));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_357_revolver")),
                Is.EqualTo(CoopSoldierWeaponClass.Sidearm));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_compact_45")),
                Is.EqualTo(CoopSoldierWeaponClass.AssaultRifle));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_ar556_carbine")),
                Is.EqualTo(CoopSoldierWeaponClass.AssaultRifle));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_m870_pump")),
                Is.EqualTo(CoopSoldierWeaponClass.Rifle));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_mk14_scout")),
                Is.EqualTo(CoopSoldierWeaponClass.Rifle));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(new WeaponId("wpn_arc_disruptor")),
                Is.EqualTo(CoopSoldierWeaponClass.Rifle));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass("wpn_acoustic_pulse"),
                Is.EqualTo(CoopSoldierWeaponClass.Heavy));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass("melee_crowbar"),
                Is.EqualTo(CoopSoldierWeaponClass.Melee1H));
            Assert.That(CoopPlayerAnimationMapper.ResolveWeaponClass(string.Empty),
                Is.EqualTo(CoopSoldierWeaponClass.Unarmed));
        }

        [Test]
        public void LocalLocomotionAxes_ProjectsWorldVelocityDeterministicallyAcrossYaws()
        {
            // Facing +Z (yaw = 0): world +Z velocity -> MoveX = 0, MoveY = +1.0
            CoopPlayerAnimationMapper.ComputeLocalLocomotionAxes(
                new Vec3(0f, 0f, 5.4f),
                yawDeg: 0f,
                referenceRunSpeedMps: 5.4f,
                out float mx0,
                out float my0,
                out float spd0);
            Assert.That(mx0, Is.EqualTo(0f).Within(0.001f));
            Assert.That(my0, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(spd0, Is.EqualTo(1.0f).Within(0.001f));

            // Facing +X (yaw = 90): world +X velocity (sprint 5.4 * 1.45) -> MoveX = 0, MoveY = +1.45
            CoopPlayerAnimationMapper.ComputeLocalLocomotionAxes(
                new Vec3(5.4f * 1.45f, 0f, 0f),
                yawDeg: 90f,
                referenceRunSpeedMps: 5.4f,
                out float mx90,
                out float my90,
                out float spd90);
            Assert.That(mx90, Is.EqualTo(0f).Within(0.001f));
            Assert.That(my90, Is.EqualTo(1.45f).Within(0.001f));
            Assert.That(spd90, Is.EqualTo(1.45f).Within(0.001f));

            // Facing +Z (yaw = 0): pure strafe right (+X) -> MoveX = +1.0, MoveY = 0
            CoopPlayerAnimationMapper.ComputeLocalLocomotionAxes(
                new Vec3(5.4f, 0f, 0f),
                yawDeg: 0f,
                referenceRunSpeedMps: 5.4f,
                out float mxStrafe,
                out float myStrafe,
                out _);
            Assert.That(mxStrafe, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(myStrafe, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void PostureResolution_EnforcesPriority_DeadOverDownedOverAirborneOverCrouchOverStand()
        {
            Assert.That(CoopPlayerAnimationMapper.ResolvePosture(isDead: true, isDowned: true, isGrounded: false, isCrouching: true),
                Is.EqualTo(CoopSoldierPosture.Dead));
            Assert.That(CoopPlayerAnimationMapper.ResolvePosture(isDead: false, isDowned: true, isGrounded: false, isCrouching: true),
                Is.EqualTo(CoopSoldierPosture.DownedProne));
            Assert.That(CoopPlayerAnimationMapper.ResolvePosture(isDead: false, isDowned: false, isGrounded: false, isCrouching: true),
                Is.EqualTo(CoopSoldierPosture.Airborne));
            Assert.That(CoopPlayerAnimationMapper.ResolvePosture(isDead: false, isDowned: false, isGrounded: true, isCrouching: true),
                Is.EqualTo(CoopSoldierPosture.Crouching));
            Assert.That(CoopPlayerAnimationMapper.ResolvePosture(isDead: false, isDowned: false, isGrounded: true, isCrouching: false),
                Is.EqualTo(CoopSoldierPosture.Standing));
        }

        [Test]
        public void BuildState_SanitizesNaNAndInfinityInputsAndPreservesBalanceCatalogChecksum()
        {
            CoopPlayerAnimationState sanitized = CoopPlayerAnimationMapper.BuildState(
                new Vec3(float.NaN, 0f, float.PositiveInfinity),
                yawDeg: float.NaN,
                pitchDeg: float.NegativeInfinity,
                new WeaponId("wpn_ar556_carbine"),
                isAiming: true,
                isSprinting: true,
                isReloading: true,
                isGrounded: true,
                isDowned: true,
                isDead: false,
                isBleeding: true);

            Assert.That(sanitized.MoveX, Is.EqualTo(0f));
            Assert.That(sanitized.MoveY, Is.EqualTo(0f));
            Assert.That(sanitized.AimPitchNormalized, Is.EqualTo(0f));
            Assert.That(sanitized.IsAiming, Is.False);
            Assert.That(sanitized.IsSprinting, Is.False);
            Assert.That(sanitized.IsReloading, Is.False);
            Assert.That(sanitized.Posture, Is.EqualTo(CoopSoldierPosture.DownedProne));

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            Assert.That(catalog.ComputeChecksum().Hex, Is.EqualTo(ExpectedChecksum));
        }
    }
}
