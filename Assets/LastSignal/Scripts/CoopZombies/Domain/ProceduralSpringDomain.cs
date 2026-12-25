using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Engine-free 3D float vector for Pure C# Domain spring solvers (no UnityEngine references).
    /// </summary>
    public struct Float3 : IEquatable<Float3>
    {
        public float X;
        public float Y;
        public float Z;

        public static readonly Float3 Zero = new Float3(0f, 0f, 0f);

        public Float3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsFinite => IsFiniteScalar(X) && IsFiniteScalar(Y) && IsFiniteScalar(Z);

        public float MagnitudeSquared => X * X + Y * Y + Z * Z;

        public float Magnitude => (float)Math.Sqrt(MagnitudeSquared);

        public Float3 Sanitized()
        {
            return new Float3(
                IsFiniteScalar(X) ? X : 0f,
                IsFiniteScalar(Y) ? Y : 0f,
                IsFiniteScalar(Z) ? Z : 0f);
        }

        public Float3 Clamp(float min, float max)
        {
            return new Float3(
                ClampScalar(X, min, max),
                ClampScalar(Y, min, max),
                ClampScalar(Z, min, max));
        }

        public Float3 ClampAxes(Float3 min, Float3 max)
        {
            return new Float3(
                ClampScalar(X, min.X, max.X),
                ClampScalar(Y, min.Y, max.Y),
                ClampScalar(Z, min.Z, max.Z));
        }

        public static Float3 operator +(Float3 a, Float3 b) => new Float3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Float3 operator -(Float3 a, Float3 b) => new Float3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Float3 operator -(Float3 a) => new Float3(-a.X, -a.Y, -a.Z);
        public static Float3 operator *(Float3 a, float s) => new Float3(a.X * s, a.Y * s, a.Z * s);
        public static Float3 operator *(float s, Float3 a) => new Float3(a.X * s, a.Y * s, a.Z * s);

        public static bool operator ==(Float3 a, Float3 b) => a.Equals(b);
        public static bool operator !=(Float3 a, Float3 b) => !a.Equals(b);

        public bool Equals(Float3 other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is Float3 other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                hash = (hash * 397) ^ Z.GetHashCode();
                return hash;
            }
        }

        internal static bool IsFiniteScalar(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static float ClampScalar(float v, float min, float max)
        {
            if (!IsFiniteScalar(v))
                return min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    /// <summary>
    /// Analytical closed-form 1D damped harmonic oscillator with dt clamping and NaN/Infinity guards.
    /// Zero allocations, frame-rate independent across 30..240+ FPS.
    /// </summary>
    public struct SpringDamperFloat
    {
        public const float MaxStepSeconds = 0.05f;
        private const float TwoPi = 6.283185307179586f;
        private const float SettleEpsilon = 1e-6f;

        public float Value;
        public float Velocity;

        public void Impulse(float velocityDelta)
        {
            if (!Float3.IsFiniteScalar(velocityDelta))
                return;

            if (!Float3.IsFiniteScalar(Velocity))
                Velocity = 0f;

            Velocity += velocityDelta;
        }

        public float Step(float target, float frequencyHz, float dampingRatio, float dt)
        {
            StepScalar(
                ref Value,
                ref Velocity,
                target,
                frequencyHz,
                dampingRatio,
                dt);
            return Value;
        }

        public void Reset(float value = 0f)
        {
            Value = Float3.IsFiniteScalar(value) ? value : 0f;
            Velocity = 0f;
        }

        internal static void StepScalar(
            ref float value,
            ref float velocity,
            float target,
            float frequencyHz,
            float dampingRatio,
            float dt)
        {
            if (!Float3.IsFiniteScalar(value)) value = 0f;
            if (!Float3.IsFiniteScalar(velocity)) velocity = 0f;
            if (!Float3.IsFiniteScalar(target)) target = 0f;

            float clampedDt = Float3.ClampScalar(dt, 0f, MaxStepSeconds);
            if (clampedDt <= 0f)
                return;

            float freq = Float3.ClampScalar(frequencyHz, 0f, 120f);
            float zeta = Float3.ClampScalar(dampingRatio, 0.01f, 10f);

            if (freq <= 0.0001f)
            {
                value += velocity * clampedDt;
                if (!Float3.IsFiniteScalar(value)) value = target;
                return;
            }

            double omega = TwoPi * freq;
            double x0 = (double)value - target;
            double v0 = velocity;
            double t = clampedDt;

            double nextX;
            double nextV;

            if (zeta < 0.9999f)
            {
                // Under-damped analytical solution
                double z = zeta;
                double omegaD = omega * Math.Sqrt(1.0 - z * z);
                double expTerm = Math.Exp(-z * omega * t);
                double b = (v0 + z * omega * x0) / omegaD;
                double cos = Math.Cos(omegaD * t);
                double sin = Math.Sin(omegaD * t);

                nextX = expTerm * (x0 * cos + b * sin);
                nextV = expTerm * ((b * omegaD - x0 * z * omega) * cos - (x0 * omegaD + b * z * omega) * sin);
            }
            else if (zeta <= 1.0001f)
            {
                // Critically damped analytical solution
                double expTerm = Math.Exp(-omega * t);
                double c2 = v0 + omega * x0;
                double poly = x0 + c2 * t;

                nextX = expTerm * poly;
                nextV = expTerm * (c2 - omega * poly);
            }
            else
            {
                // Over-damped analytical solution
                double z = zeta;
                double gamma = omega * Math.Sqrt(z * z - 1.0);
                double r1 = -omega * z + gamma;
                double r2 = -omega * z - gamma;
                double c1 = (v0 - r2 * x0) / (2.0 * gamma);
                double c2 = x0 - c1;
                double e1 = Math.Exp(r1 * t);
                double e2 = Math.Exp(r2 * t);

                nextX = c1 * e1 + c2 * e2;
                nextV = c1 * r1 * e1 + c2 * r2 * e2;
            }

            if (Math.Abs(nextX) < SettleEpsilon && Math.Abs(nextV) < SettleEpsilon)
            {
                value = target;
                velocity = 0f;
                return;
            }

            float nextVal = (float)(target + nextX);
            float nextVel = (float)nextV;
            value = Float3.IsFiniteScalar(nextVal) ? nextVal : target;
            velocity = Float3.IsFiniteScalar(nextVel) ? nextVel : 0f;
        }
    }

    /// <summary>
    /// Analytical closed-form 3D damped harmonic oscillator using Pure C# Float3.
    /// Zero allocations, dt clamped to [0, 0.05]s.
    /// </summary>
    public struct SpringDamper3D
    {
        public Float3 Value;
        public Float3 Velocity;

        public void Impulse(Float3 velocityDelta)
        {
            Float3 safeDelta = velocityDelta.Sanitized();
            Value = Value.Sanitized();
            Velocity = Velocity.Sanitized() + safeDelta;
        }

        public Float3 Step(Float3 target, float frequencyHz, float dampingRatio, float dt)
        {
            Float3 safeTarget = target.Sanitized();
            SpringDamperFloat.StepScalar(ref Value.X, ref Velocity.X, safeTarget.X, frequencyHz, dampingRatio, dt);
            SpringDamperFloat.StepScalar(ref Value.Y, ref Velocity.Y, safeTarget.Y, frequencyHz, dampingRatio, dt);
            SpringDamperFloat.StepScalar(ref Value.Z, ref Velocity.Z, safeTarget.Z, frequencyHz, dampingRatio, dt);
            return Value;
        }

        public void Reset(Float3 value = default)
        {
            Value = value.Sanitized();
            Velocity = Float3.Zero;
        }
    }
}
