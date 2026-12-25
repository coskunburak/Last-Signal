using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum FootSide : byte
    {
        Left = 0,
        Right = 1
    }

    public enum FootstepEvent : byte
    {
        None = 0,
        LeftPlanted = 1,
        RightPlanted = 2
    }

    public struct GaitCadenceConfig
    {
        public float StrideLengthWalk;
        public float StrideLengthSprint;
        public float StrideLengthCrouch;
        public float ReferenceWalkSpeedMps;
        public float TacticalWalkSpeedMps;

        public float WeaponBobAmpX;
        public float WeaponBobAmpY;
        public float WeaponRollAmpDeg;
        public float WeaponPitchAmpDeg;
        public float WeaponSprintBobAmpX;
        public float WeaponSprintBobAmpY;
        public float WeaponSprintRollAmpDeg;
        public float WeaponPhaseLagCycles;

        public float CameraBobAmpY;
        public float CameraBobAmpX;
        public float CameraRollAmpDeg;
        public float CameraPitchAmpDeg;
        public float CameraStrafeRollDeg;

        public float CameraCrouchBobAmpY;
        public float CameraCrouchBobAmpX;
        public float CameraCrouchRollAmpDeg;
        public float CameraCrouchPitchAmpDeg;
        public float CameraCrouchStrafeRollDeg;

        public float CameraSprintBobAmpY;
        public float CameraSprintBobAmpX;
        public float CameraSprintRollAmpDeg;
        public float CameraSprintPitchAmpDeg;
        public float CameraSprintStrafeRollDeg;

        public float CameraAdsBobAmpY;
        public float CameraAdsBobAmpX;
        public float CameraAdsRollAmpDeg;
        public float CameraAdsPitchAmpDeg;
        public float CameraAdsStrafeRollDeg;

        public float StrafeBankMaxDeg;
        public float MomentumPitchGain;
        public float AccelInertiaZMax;
        public float BrakeDipYMax;

        public static GaitCadenceConfig CreateDefault()
        {
            return new GaitCadenceConfig
            {
                StrideLengthWalk = 2.30f,
                StrideLengthSprint = 2.80f,
                StrideLengthCrouch = 1.75f,
                ReferenceWalkSpeedMps = GaitCadenceSolver.ReferenceWalkSpeedMps,
                TacticalWalkSpeedMps = GaitCadenceSolver.TacticalWalkSpeedMps,

                WeaponBobAmpX = 0.012f,
                WeaponBobAmpY = 0.014f,
                WeaponRollAmpDeg = 1.6f,
                WeaponPitchAmpDeg = 1.2f,
                WeaponSprintBobAmpX = 0.020f,
                WeaponSprintBobAmpY = 0.018f,
                WeaponSprintRollAmpDeg = 3.2f,
                WeaponPhaseLagCycles = 0.14f,

                CameraBobAmpY = 0.032f,
                CameraBobAmpX = 0.018f,
                CameraRollAmpDeg = 0.78f,
                CameraPitchAmpDeg = 0.55f,
                CameraStrafeRollDeg = 1.20f,

                CameraCrouchBobAmpY = 0.019f,
                CameraCrouchBobAmpX = 0.012f,
                CameraCrouchRollAmpDeg = 0.52f,
                CameraCrouchPitchAmpDeg = 0.38f,
                CameraCrouchStrafeRollDeg = 0.80f,

                CameraSprintBobAmpY = 0.056f,
                CameraSprintBobAmpX = 0.032f,
                CameraSprintRollAmpDeg = 1.55f,
                CameraSprintPitchAmpDeg = 1.00f,
                CameraSprintStrafeRollDeg = 1.50f,

                CameraAdsBobAmpY = 0.010f,
                CameraAdsBobAmpX = 0.005f,
                CameraAdsRollAmpDeg = 0.25f,
                CameraAdsPitchAmpDeg = 0.20f,
                CameraAdsStrafeRollDeg = 0.40f,

                StrafeBankMaxDeg = 2.8f,
                MomentumPitchGain = 0.18f,
                AccelInertiaZMax = 0.010f,
                BrakeDipYMax = 0.006f
            };
        }
    }

    public struct GaitStepOutput
    {
        public Float3 WeaponPosOffset;
        public Float3 WeaponRotOffsetDeg;
        public Float3 CameraRotOffsetDeg;
        public float CameraVerticalOffset;
        public float CameraLateralOffset;
        public float CameraPitchOffsetDeg;
        public float CameraStrafeRollDeg;
        public float NormalizedPhase01;
        public float WeaponPhase01;
        public bool TriggeredFootstep;
        public FootSide LastFootSide;
        public FootstepEvent FootstepEvent;
        public float ImpactStrength;
        public bool TriggeredWeaponHeelSettle;
        public FootSide WeaponSettleFootSide;
        public float NormalizedSpreadContribution;
    }

    /// <summary>
    /// Pure C# Ready-or-Not distance-driven biomechanical gait solver (S-CHAR-05.1).
    /// Advances stride phase from horizontal displacement using long geared-operator strides
    /// (~2.20m-2.35m full L+R cycle), shapes asymmetric heel-strike weight transfer,
    /// phase-lags weapon secondary inertia, and emits deterministic footstep events.
    /// Zero engine dependencies, zero allocations, dt clamped to [0, 0.05]s.
    /// </summary>
    public struct GaitCadenceSolver
    {
        public const float MaxStepSeconds = 0.05f;
        public const float MinActiveSpeedMps = 0.08f;
        public const float ReferenceWalkSpeedMps = 5.4f;
        public const float TacticalWalkSpeedMps = 2.00f;
        public const float TwoPi = 6.283185307179586f;
        public const float LeftStrikePhaseRad = 0.0f;
        public const float RightStrikePhaseRad = 3.141592653589793f;

        public float StridePhaseRad;

        private float _smoothedIntensity;
        private float _smoothedStrafeNorm;
        private FootSide _lastFootSide;
        private FootSide _lastWeaponSettleSide;

        public GaitStepOutput Step(
            in GaitCadenceConfig config,
            float horizontalSpeed,
            float strafeSpeed,
            float forwardAccel,
            bool isGrounded,
            bool isCrouching,
            bool isSprinting,
            float adsAlpha,
            float dt)
        {
            float clampedDt = SanitizeAndClamp(dt, 0f, MaxStepSeconds, 0f);
            float safeSpeed = Math.Max(0f, SanitizeScalar(horizontalSpeed, 0f));
            float safeStrafe = SanitizeScalar(strafeSpeed, 0f);
            float safeForwardAccel = SanitizeScalar(forwardAccel, 0f);
            float clampedAds = SanitizeAndClamp(adsAlpha, 0f, 1f, 0f);

            float refWalkSpeed = config.ReferenceWalkSpeedMps > 0.1f
                ? SanitizeAndClamp(config.ReferenceWalkSpeedMps, 1.0f, 12.0f, ReferenceWalkSpeedMps)
                : ReferenceWalkSpeedMps;
            float tacticalWalkSpeed = config.TacticalWalkSpeedMps > 0.1f
                ? SanitizeAndClamp(config.TacticalWalkSpeedMps, 0.5f, 6.0f, TacticalWalkSpeedMps)
                : TacticalWalkSpeedMps;
            float strideLength = ResolveStrideLength(in config, isCrouching, isSprinting);

            float rawSpeedRatio = SanitizeAndClamp(safeSpeed / refWalkSpeed, 0f, 1.6f, 0f);
            float gatedIntensity = SmoothStep(0.15f, 1.0f, Math.Min(1.0f, rawSpeedRatio));
            if (rawSpeedRatio > 1.0f)
                gatedIntensity += (rawSpeedRatio - 1.0f) * 0.45f;

            float phaseLag = SanitizeAndClamp(
                config.WeaponPhaseLagCycles > 0.0001f ? config.WeaponPhaseLagCycles : 0.14f,
                0f,
                0.35f,
                0.14f);

            bool triggeredFootstep = false;
            FootstepEvent footstepEvent = FootstepEvent.None;
            bool triggeredWeaponSettle = false;

            double prevPhaseRad = SanitizePhase(StridePhaseRad);
            double prevPhase01 = prevPhaseRad / TwoPi;
            double prevWeapon01 = Wrap01(prevPhase01 - phaseLag);

            if (!isGrounded || safeSpeed < MinActiveSpeedMps)
            {
                StridePhaseRad = (float)prevPhaseRad;
                if (clampedDt > 0f)
                {
                    float decay = (float)Math.Exp(-10.0 * clampedDt);
                    _smoothedIntensity *= decay;
                    if (_smoothedIntensity < 1e-5f)
                        _smoothedIntensity = 0f;
                }
            }
            else
            {
                if (clampedDt > 0f)
                {
                    float riseBlend = 1.0f - (float)Math.Exp(-12.0 * clampedDt);
                    _smoothedIntensity += (gatedIntensity - _smoothedIntensity) * riseBlend;

                    double distanceScale = tacticalWalkSpeed / refWalkSpeed;
                    double deltaCycles = ((double)safeSpeed * clampedDt * distanceScale) / strideLength;
                    double unwrappedNext01 = prevPhase01 + deltaCycles;

                    double latestCrossing = -1.0;
                    CheckCycleCrossing(prevPhase01, unwrappedNext01, 0.5, FootSide.Right, ref triggeredFootstep, ref latestCrossing, ref _lastFootSide);
                    CheckCycleCrossing(prevPhase01, unwrappedNext01, 1.0, FootSide.Left, ref triggeredFootstep, ref latestCrossing, ref _lastFootSide);
                    CheckCycleCrossing(prevPhase01, unwrappedNext01, 1.5, FootSide.Right, ref triggeredFootstep, ref latestCrossing, ref _lastFootSide);
                    CheckCycleCrossing(prevPhase01, unwrappedNext01, 2.0, FootSide.Left, ref triggeredFootstep, ref latestCrossing, ref _lastFootSide);

                    if (triggeredFootstep)
                    {
                        footstepEvent = _lastFootSide == FootSide.Left
                            ? FootstepEvent.LeftPlanted
                            : FootstepEvent.RightPlanted;
                    }

                    double unwrappedWeaponNext01 = prevWeapon01 + deltaCycles;
                    double latestWeaponCrossing = -1.0;
                    CheckCycleCrossing(prevWeapon01, unwrappedWeaponNext01, 0.5, FootSide.Right, ref triggeredWeaponSettle, ref latestWeaponCrossing, ref _lastWeaponSettleSide);
                    CheckCycleCrossing(prevWeapon01, unwrappedWeaponNext01, 1.0, FootSide.Left, ref triggeredWeaponSettle, ref latestWeaponCrossing, ref _lastWeaponSettleSide);
                    CheckCycleCrossing(prevWeapon01, unwrappedWeaponNext01, 1.5, FootSide.Right, ref triggeredWeaponSettle, ref latestWeaponCrossing, ref _lastWeaponSettleSide);
                    CheckCycleCrossing(prevWeapon01, unwrappedWeaponNext01, 2.0, FootSide.Left, ref triggeredWeaponSettle, ref latestWeaponCrossing, ref _lastWeaponSettleSide);

                    double wrappedNext01 = Wrap01(unwrappedNext01);
                    StridePhaseRad = (float)(wrappedNext01 * TwoPi);
                }
                else
                {
                    _smoothedIntensity = gatedIntensity;
                    StridePhaseRad = (float)prevPhaseRad;
                }
            }

            float targetStrafeNorm = isGrounded
                ? SanitizeAndClamp(safeStrafe / refWalkSpeed, -1f, 1f, 0f)
                : 0f;
            if (clampedDt > 0f)
            {
                float strafeBlend = 1.0f - (float)Math.Exp(-12.0 * clampedDt);
                _smoothedStrafeNorm += (targetStrafeNorm - _smoothedStrafeNorm) * strafeBlend;
                if (Math.Abs(_smoothedStrafeNorm) < 1e-5f && Math.Abs(targetStrafeNorm) < 1e-5f)
                    _smoothedStrafeNorm = 0f;
            }
            else
            {
                _smoothedStrafeNorm = targetStrafeNorm;
            }

            float intensity = SanitizeAndClamp(_smoothedIntensity, 0f, 1.5f, 0f);
            double phase01 = SanitizePhase(StridePhaseRad) / TwoPi;
            double weaponPhase01 = Wrap01(phase01 - phaseLag);

            // Asymmetric heel-strike waveform for head
            float camYWave = EvaluateAsymmetricVerticalWave(phase01);
            float camYUnit = (camYWave - 0.65f) / 1.65f; // -1.0 at heel-strike trough, +0.212 at rise apex
            float camXWave = -(float)Math.Cos(TwoPi * (phase01 - 0.08)); // -1 Left after 0.0, +1 Right after 0.5
            float camRollWave = (float)Math.Cos(TwoPi * (phase01 - 0.08)); // +Z tilts Left after 0.0, -Z tilts Right after 0.5
            float camPitchWave = 0.5f * (1f - camYWave); // [0..1], peaks +nose-down right after heel-strike

            ResolveCameraAmplitudes(
                in config,
                isCrouching,
                isSprinting,
                clampedAds,
                out float camAmpY,
                out float camAmpX,
                out float camAmpRoll,
                out float camAmpPitch,
                out float camStrafeRollMax);

            float cy = camYUnit * camAmpY * intensity;
            float cx = camXWave * camAmpX * intensity;
            float cPitch = camPitchWave * camAmpPitch * intensity;
            float cStrafeRoll = -_smoothedStrafeNorm * camStrafeRollMax;
            float cRoll = camRollWave * camAmpRoll * intensity + cStrafeRoll;

            float impactStrength = 0f;
            if (footstepEvent != FootstepEvent.None)
            {
                float postureWeight = isSprinting ? 1.0f : (isCrouching ? 0.55f : 0.80f);
                impactStrength = SanitizeAndClamp(postureWeight * (0.40f + 0.60f * Math.Min(1.0f, gatedIntensity)), 0f, 1f, 0.5f);
            }

            // Phase-lagged asymmetric weapon gait + start/stop inertia
            float wYWave = EvaluateAsymmetricVerticalWave(weaponPhase01);
            float wYUnit = (wYWave - 0.65f) / 1.65f;
            float wXWave = -(float)Math.Cos(TwoPi * (weaponPhase01 - 0.08));
            float wRollWave = (float)Math.Cos(TwoPi * (weaponPhase01 - 0.08));
            float wPitchWave = 0.5f * (1f - wYWave);

            float weaponAdsAtten = 1.0f - (0.82f * clampedAds);
            float wAmpX;
            float wAmpY;
            float wAmpRoll;
            float wAmpPitch = SanitizeNonNegative(config.WeaponPitchAmpDeg > 0f ? config.WeaponPitchAmpDeg : 1.2f);
            if (isSprinting)
            {
                wAmpX = SanitizeNonNegative(config.WeaponSprintBobAmpX > 0f ? config.WeaponSprintBobAmpX : config.WeaponBobAmpX * 1.5f);
                wAmpY = SanitizeNonNegative(config.WeaponSprintBobAmpY > 0f ? config.WeaponSprintBobAmpY : config.WeaponBobAmpY * 1.35f);
                wAmpRoll = SanitizeNonNegative(config.WeaponSprintRollAmpDeg > 0f ? config.WeaponSprintRollAmpDeg : config.WeaponRollAmpDeg * 1.8f);
                wAmpPitch *= 1.35f;
            }
            else if (isCrouching)
            {
                wAmpX = SanitizeNonNegative(config.WeaponBobAmpX) * 0.70f;
                wAmpY = SanitizeNonNegative(config.WeaponBobAmpY) * 0.70f;
                wAmpRoll = SanitizeNonNegative(config.WeaponRollAmpDeg) * 0.70f;
                wAmpPitch *= 0.75f;
            }
            else
            {
                wAmpX = SanitizeNonNegative(config.WeaponBobAmpX);
                wAmpY = SanitizeNonNegative(config.WeaponBobAmpY);
                wAmpRoll = SanitizeNonNegative(config.WeaponRollAmpDeg);
            }

            float strafeBankMaxDeg = SanitizeNonNegative(config.StrafeBankMaxDeg);
            float momentumPitchGain = SanitizeNonNegative(config.MomentumPitchGain);
            float accelInertiaZMax = SanitizeNonNegative(config.AccelInertiaZMax > 0f ? config.AccelInertiaZMax : 0.010f);
            float brakeDipYMax = SanitizeNonNegative(config.BrakeDipYMax > 0f ? config.BrakeDipYMax : 0.006f);

            float accelNorm = SanitizeAndClamp(safeForwardAccel / 16f, -1f, 1f, 0f);
            float inertiaZ = -accelNorm * accelInertiaZMax * weaponAdsAtten;
            float brakeDipY = accelNorm < 0f ? (accelNorm * brakeDipYMax * weaponAdsAtten) : 0f;
            float accelPitch = SanitizeAndClamp(-safeForwardAccel * momentumPitchGain, -3.5f, 3.5f, 0f) * weaponAdsAtten;

            float wx = wXWave * wAmpX * intensity * weaponAdsAtten;
            float wy = (wYUnit * wAmpY * intensity * weaponAdsAtten) + brakeDipY;
            float wRoll = (wRollWave * wAmpRoll * intensity * weaponAdsAtten) + (-_smoothedStrafeNorm * strafeBankMaxDeg * weaponAdsAtten);
            float wPitch = (wPitchWave * wAmpPitch * intensity * weaponAdsAtten) + accelPitch;

            return new GaitStepOutput
            {
                WeaponPosOffset = new Float3(wx, wy, inertiaZ),
                WeaponRotOffsetDeg = new Float3(wPitch, 0f, wRoll),
                CameraRotOffsetDeg = new Float3(cPitch, 0f, cRoll),
                CameraVerticalOffset = cy,
                CameraLateralOffset = cx,
                CameraPitchOffsetDeg = cPitch,
                CameraStrafeRollDeg = cStrafeRoll,
                NormalizedPhase01 = (float)phase01,
                WeaponPhase01 = (float)weaponPhase01,
                TriggeredFootstep = triggeredFootstep,
                LastFootSide = _lastFootSide,
                FootstepEvent = footstepEvent,
                ImpactStrength = impactStrength,
                TriggeredWeaponHeelSettle = triggeredWeaponSettle,
                WeaponSettleFootSide = _lastWeaponSettleSide,
                NormalizedSpreadContribution = Math.Min(1.5f, intensity)
            };
        }

        public void Reset()
        {
            StridePhaseRad = 0f;
            _smoothedIntensity = 0f;
            _smoothedStrafeNorm = 0f;
            _lastFootSide = FootSide.Left;
            _lastWeaponSettleSide = FootSide.Left;
        }

        public static float EvaluateAsymmetricVerticalWave(double phase01)
        {
            double shifted = phase01 - 0.08;
            double raw = -Math.Cos(4.0 * Math.PI * shifted) + 0.30 * Math.Sin(8.0 * Math.PI * shifted);
            double norm = raw / 1.1365;
            if (norm < -1.0) return -1f;
            if (norm > 1.0) return 1f;
            return (float)norm;
        }

        private static void ResolveCameraAmplitudes(
            in GaitCadenceConfig config,
            bool isCrouching,
            bool isSprinting,
            float adsAlpha,
            out float ampY,
            out float ampX,
            out float ampRoll,
            out float ampPitch,
            out float strafeRollMax)
        {
            float hipY;
            float hipX;
            float hipRoll;
            float hipPitch;
            float hipStrafe;

            if (isCrouching)
            {
                hipY = SanitizePositiveOrFallback(config.CameraCrouchBobAmpY, 0.019f);
                hipX = SanitizePositiveOrFallback(config.CameraCrouchBobAmpX, 0.012f);
                hipRoll = SanitizePositiveOrFallback(config.CameraCrouchRollAmpDeg, 0.52f);
                hipPitch = SanitizePositiveOrFallback(config.CameraCrouchPitchAmpDeg, 0.38f);
                hipStrafe = SanitizePositiveOrFallback(config.CameraCrouchStrafeRollDeg, 0.80f);
            }
            else if (isSprinting)
            {
                hipY = SanitizePositiveOrFallback(config.CameraSprintBobAmpY, 0.056f);
                hipX = SanitizePositiveOrFallback(config.CameraSprintBobAmpX, 0.032f);
                hipRoll = SanitizePositiveOrFallback(config.CameraSprintRollAmpDeg, 1.55f);
                hipPitch = SanitizePositiveOrFallback(config.CameraSprintPitchAmpDeg, 1.00f);
                hipStrafe = SanitizePositiveOrFallback(config.CameraSprintStrafeRollDeg, 1.50f);
            }
            else
            {
                hipY = SanitizeNonNegative(config.CameraBobAmpY);
                hipX = SanitizePositiveOrFallback(config.CameraBobAmpX, 0.018f);
                hipRoll = SanitizeNonNegative(config.CameraRollAmpDeg);
                hipPitch = SanitizePositiveOrFallback(config.CameraPitchAmpDeg, 0.55f);
                hipStrafe = SanitizePositiveOrFallback(config.CameraStrafeRollDeg, 1.20f);
            }

            float adsY = SanitizePositiveOrFallback(config.CameraAdsBobAmpY, 0.010f);
            float adsX = SanitizePositiveOrFallback(config.CameraAdsBobAmpX, 0.005f);
            float adsRoll = SanitizePositiveOrFallback(config.CameraAdsRollAmpDeg, 0.25f);
            float adsPitch = SanitizePositiveOrFallback(config.CameraAdsPitchAmpDeg, 0.20f);
            float adsStrafe = SanitizePositiveOrFallback(config.CameraAdsStrafeRollDeg, 0.40f);

            ampY = hipY + (adsY - hipY) * adsAlpha;
            ampX = hipX + (adsX - hipX) * adsAlpha;
            ampRoll = hipRoll + (adsRoll - hipRoll) * adsAlpha;
            ampPitch = hipPitch + (adsPitch - hipPitch) * adsAlpha;
            strafeRollMax = hipStrafe + (adsStrafe - hipStrafe) * adsAlpha;
        }

        private static void CheckCycleCrossing(
            double prevPhase01,
            double unwrappedNext01,
            double threshold01,
            FootSide side,
            ref bool triggered,
            ref double latestCrossing,
            ref FootSide lastSide)
        {
            if (prevPhase01 < threshold01 && unwrappedNext01 >= threshold01 && threshold01 > latestCrossing)
            {
                triggered = true;
                latestCrossing = threshold01;
                lastSide = side;
            }
        }

        private static float ResolveStrideLength(in GaitCadenceConfig config, bool isCrouching, bool isSprinting)
        {
            float raw;
            if (isCrouching)
                raw = config.StrideLengthCrouch > 0.01f ? config.StrideLengthCrouch : 1.75f;
            else if (isSprinting)
                raw = config.StrideLengthSprint > 0.01f ? config.StrideLengthSprint : 2.80f;
            else
                raw = config.StrideLengthWalk > 0.01f ? config.StrideLengthWalk : 2.30f;

            return raw < 0.25f ? 0.25f : raw;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (edge1 <= edge0)
                return x >= edge1 ? 1f : 0f;
            float t = SanitizeAndClamp((x - edge0) / (edge1 - edge0), 0f, 1f, 0f);
            return t * t * (3f - 2f * t);
        }

        private static double Wrap01(double value)
        {
            double w = value % 1.0;
            if (w < 0.0)
                w += 1.0;
            return w;
        }

        private static double SanitizePhase(float phase)
        {
            if (float.IsNaN(phase) || float.IsInfinity(phase))
                return 0.0;

            double wrapped = phase % TwoPi;
            if (wrapped < 0.0)
                wrapped += TwoPi;
            return wrapped;
        }

        private static float SanitizeScalar(float value, float fallback)
        {
            return (float.IsNaN(value) || float.IsInfinity(value)) ? fallback : value;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        private static float SanitizePositiveOrFallback(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                return fallback;
            return value;
        }

        private static float SanitizeAndClamp(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
