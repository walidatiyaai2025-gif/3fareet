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
