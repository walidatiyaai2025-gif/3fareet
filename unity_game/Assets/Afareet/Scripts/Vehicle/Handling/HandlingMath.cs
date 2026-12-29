using System;

namespace Afareet.Vehicle.Handling
{
    /// <summary>
    /// Small deterministic math helpers shared by every handling policy.
    /// Pure System math only: no UnityEngine, so all policies built on this
    /// are EditMode-testable and could run on a headless simulation tick.
    /// </summary>
    public static class HandlingMath
    {
        public const float Epsilon = 0.0001f;

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>Non-finite sensor/input values degrade to a neutral fallback
        /// instead of pinning a clamp or poisoning a transform with NaN.</summary>
        public static float FiniteOr(float value, float fallback)
        {
            return IsFinite(value) ? value : fallback;
        }

        /// <summary>
        /// Saturating clamp (tanh): near-linear for small inputs, approaches
        /// +/-limit asymptotically with no slope kink at the limit, so body
        /// roll/pitch and load cues ease into their cap instead of hitting it.
        /// </summary>
        public static float SoftClamp(float value, float limit)
        {
            if (!IsFinite(limit) || limit <= 0f)
                throw new ArgumentOutOfRangeException(nameof(limit));
            var x = FiniteOr(value, 0f) / limit;
            // tanh via exp; clamp the exponent argument against overflow.
            var e = Math.Exp(2d * Math.Max(-20d, Math.Min(20d, x)));
            return (float)(limit * ((e - 1d) / (e + 1d)));
        }

        public static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value)) return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static float Clamp01(float value)
        {
            return Clamp(value, 0f, 1f);
        }

        public static float Lerp(float from, float to, float t)
        {
            return from + ((to - from) * Clamp01(t));
        }

        /// <summary>Smoothstep easing of a 0..1 input (zero slope at both ends).</summary>
        public static float SmoothStep01(float t)
        {
            var x = Clamp01(t);
            return x * x * (3f - (2f * x));
        }

        /// <summary>
        /// Frame-rate independent exponential approach. <paramref name="ratePerSecond"/>
        /// is roughly "fraction of the remaining gap closed per second" scaled by
        /// the exponential; a rate of 8 settles in about half a second.
        /// </summary>
        public static float ExpDamp(float current, float target, float ratePerSecond, float deltaTime)
        {
            if (deltaTime <= 0f || ratePerSecond <= 0f)
                return current;
            var t = 1f - (float)Math.Exp(-ratePerSecond * deltaTime);
            return current + ((target - current) * t);
        }

        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (maxDelta < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxDelta));
            var delta = target - current;
            if (delta > maxDelta) return current + maxDelta;
            if (delta < -maxDelta) return current - maxDelta;
            return target;
        }

        /// <summary>Sign with a dead band: -1, 0 or +1.</summary>
        public static float Sign(float value, float deadBand = Epsilon)
        {
            if (value > deadBand) return 1f;
            if (value < -deadBand) return -1f;
            return 0f;
        }

        /// <summary>
        /// Signed power curve preserving sign: |x|^exponent * sign(x).
        /// Exponent &gt; 1 softens the centre (fine control), &lt; 1 sharpens it.
        /// </summary>
        public static float SignedPow(float value, float exponent)
        {
            if (exponent <= 0f)
                throw new ArgumentOutOfRangeException(nameof(exponent));
            var magnitude = Math.Abs(value);
            if (magnitude <= Epsilon)
                return 0f;
            return (float)Math.Pow(magnitude, exponent) * (value < 0f ? -1f : 1f);
        }

        /// <summary>
        /// Remaps |value| through a dead zone: inputs inside the zone read 0,
        /// full deflection still reads 1, sign is preserved.
        /// </summary>
        public static float ApplyDeadZone(float value, float deadZone)
        {
            var zone = Clamp(deadZone, 0f, 0.95f);
            var magnitude = Math.Abs(value);
            if (magnitude <= zone)
                return 0f;
            var scaled = (magnitude - zone) / (1f - zone);
            return Clamp(scaled, 0f, 1f) * (value < 0f ? -1f : 1f);
        }

        /// <summary>Normalised position of value between min and max, clamped 0..1.</summary>
        public static float InverseLerp(float min, float max, float value)
        {
            if (Math.Abs(max - min) <= Epsilon)
                return value >= max ? 1f : 0f;
            return Clamp01((value - min) / (max - min));
        }

        /// <summary>
        /// Tyre lateral-grip curve vs slip angle, normalised so peak = 1.
        /// Rises with zero slope at the peak, then falls gradually (zero
        /// slope at both ends of the fall) to a caller-tuned residual floor
        /// and holds it: breakaway is a predictable slide the driver can
        /// catch, never a grip cliff to zero. Symmetric in slip sign; all
        /// shape values are caller data (per class/surface), not constants.
        /// </summary>
        /// <param name="peakSlipAngleDegrees">Slip angle of maximum grip (&gt; 0).</param>
        /// <param name="residualSlipAngleDegrees">Slip angle at which grip has
        /// fallen to the residual floor (&gt; peak).</param>
        /// <param name="residualGripFraction">Grip retained past breakaway, 0..1.</param>
        public static float TireGripCurveScale(
            float slipAngleDegrees,
            float peakSlipAngleDegrees,
            float residualSlipAngleDegrees,
            float residualGripFraction)
        {
            if (!IsFinite(peakSlipAngleDegrees) || peakSlipAngleDegrees <= 0f)
                throw new ArgumentOutOfRangeException(nameof(peakSlipAngleDegrees));
            if (!IsFinite(residualSlipAngleDegrees) ||
                residualSlipAngleDegrees <= peakSlipAngleDegrees)
                throw new ArgumentOutOfRangeException(nameof(residualSlipAngleDegrees));
            if (!IsFinite(residualGripFraction) ||
                residualGripFraction < 0f || residualGripFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(residualGripFraction));

            var slip = Math.Abs(FiniteOr(slipAngleDegrees, 0f));
            if (slip <= peakSlipAngleDegrees)
                return SmoothStep01(slip / peakSlipAngleDegrees);
            var fall = SmoothStep01(
                (slip - peakSlipAngleDegrees) /
                (residualSlipAngleDegrees - peakSlipAngleDegrees));
            return Lerp(1f, residualGripFraction, fall);
        }

        /// <summary>
        /// Friction-circle (combined-slip) scale: longitudinal and lateral
        /// demand are each expressed as a fraction of available grip.
        /// Inside the circle the scale is 1; outside, demand is scaled back
        /// onto the circle (1/magnitude), so braking-while-cornering trades
        /// grip smoothly instead of one axis abruptly winning.
        /// </summary>
        public static float CombinedSlipScale(
            float longitudinalUtilization, float lateralUtilization)
        {
            var longitudinal = FiniteOr(longitudinalUtilization, 0f);
            var lateral = FiniteOr(lateralUtilization, 0f);
            var magnitude = (float)Math.Sqrt(
                (longitudinal * longitudinal) + (lateral * lateral));
            return magnitude <= 1f ? 1f : 1f / magnitude;
        }

        /// <summary>
        /// Spin severity 0..1. Exactly 0 unless BOTH grip demand exceeds
        /// the caller's gross-over-input utilisation AND slip angle exceeds
        /// the gross slip threshold, then ramps smoothly to 1 at the full
        /// thresholds. Ordinary limit driving and held drifts (high slip,
        /// demand inside the circle) never read as a spin; only gross
        /// over-input does. Thresholds are caller data.
        /// </summary>
        public static float GrossOverInputSpinSeverity01(
            float combinedUtilization,
            float slipAngleDegrees,
            float grossUtilization,
            float fullUtilization,
            float grossSlipAngleDegrees,
            float fullSlipAngleDegrees)
        {
            if (!IsFinite(grossUtilization) || grossUtilization < 1f)
                throw new ArgumentOutOfRangeException(nameof(grossUtilization));
            if (!IsFinite(fullUtilization) || fullUtilization <= grossUtilization)
                throw new ArgumentOutOfRangeException(nameof(fullUtilization));
            if (!IsFinite(grossSlipAngleDegrees) || grossSlipAngleDegrees <= 0f)
                throw new ArgumentOutOfRangeException(nameof(grossSlipAngleDegrees));
            if (!IsFinite(fullSlipAngleDegrees) ||
                fullSlipAngleDegrees <= grossSlipAngleDegrees)
                throw new ArgumentOutOfRangeException(nameof(fullSlipAngleDegrees));

            var demand = SmoothStep01(InverseLerp(
                grossUtilization, fullUtilization,
                Math.Abs(FiniteOr(combinedUtilization, 0f))));
            var slip = SmoothStep01(InverseLerp(
                grossSlipAngleDegrees, fullSlipAngleDegrees,
                Math.Abs(FiniteOr(slipAngleDegrees, 0f))));
            // Both must be gross: the weaker signal bounds severity.
            return Math.Min(demand, slip);
        }

        public static float DegreesToRadians(float degrees)
        {
            return degrees * ((float)Math.PI / 180f);
        }

        public static float RadiansToDegrees(float radians)
        {
            return radians * (180f / (float)Math.PI);
        }

        /// <summary>Shortest signed angular difference in degrees, -180..180.</summary>
        public static float WrapAngleDegrees(float degrees)
        {
            var wrapped = degrees % 360f;
            if (wrapped > 180f) wrapped -= 360f;
            if (wrapped < -180f) wrapped += 360f;
            return wrapped;
        }
    }
}
