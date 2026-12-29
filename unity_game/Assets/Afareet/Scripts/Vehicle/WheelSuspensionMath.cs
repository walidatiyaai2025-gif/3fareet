using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    public readonly struct WheelSuspensionCoefficients
    {
        public WheelSuspensionCoefficients(float springRate, float damperRate)
        {
            SpringRate = springRate;
            DamperRate = damperRate;
        }

        public float SpringRate { get; }
        public float DamperRate { get; }
    }

    /// <summary>
    /// Caller-tuned travel behaviour for one corner. All values are data
    /// (per class/surface setup), validated once at construction.
    /// </summary>
    public readonly struct WheelSuspensionTravelSettings
    {
        public WheelSuspensionTravelSettings(
            float maxCompressionMeters,
            float reboundDamperScale,
            float bumpStopStartFraction,
            float bumpStopStiffnessScale)
        {
            if (!IsFinite(maxCompressionMeters) || maxCompressionMeters <= 0f)
                throw new ArgumentOutOfRangeException(nameof(maxCompressionMeters));
            // Rebound is normally damped harder than compression (> 1) so
            // the body settles instead of bouncing off a kerb/landing.
            if (!IsFinite(reboundDamperScale) || reboundDamperScale <= 0f)
                throw new ArgumentOutOfRangeException(nameof(reboundDamperScale));
            if (!IsFinite(bumpStopStartFraction) ||
                bumpStopStartFraction < 0f || bumpStopStartFraction >= 1f)
                throw new ArgumentOutOfRangeException(nameof(bumpStopStartFraction));
            if (!IsFinite(bumpStopStiffnessScale) || bumpStopStiffnessScale < 0f)
                throw new ArgumentOutOfRangeException(nameof(bumpStopStiffnessScale));
            MaxCompressionMeters = maxCompressionMeters;
            ReboundDamperScale = reboundDamperScale;
            BumpStopStartFraction = bumpStopStartFraction;
            BumpStopStiffnessScale = bumpStopStiffnessScale;
        }

        public float MaxCompressionMeters { get; }
        /// <summary>Damper multiplier while extending (rebound) vs compressing.</summary>
        public float ReboundDamperScale { get; }
        /// <summary>Fraction of travel where the progressive bump stop engages.</summary>
        public float BumpStopStartFraction { get; }
        /// <summary>Bump-stop stiffness as a multiple of the spring rate at full travel.</summary>
        public float BumpStopStiffnessScale { get; }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    public static class WheelSuspensionMath
    {
        public const float GravityMetersPerSecondSquared = 9.81f;

        public static WheelSuspensionCoefficients Calculate(
            float rigidbodyMassKilograms,
            int supportedWheelCount,
            float naturalFrequencyHz,
            float dampingRatio)
        {
            if (!WheelSuspensionTravelSettings.IsFinite(rigidbodyMassKilograms) || rigidbodyMassKilograms <= 0f)
                throw new ArgumentOutOfRangeException(nameof(rigidbodyMassKilograms));
            if (supportedWheelCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(supportedWheelCount));
            if (!WheelSuspensionTravelSettings.IsFinite(naturalFrequencyHz) || naturalFrequencyHz <= 0f)
                throw new ArgumentOutOfRangeException(nameof(naturalFrequencyHz));
            if (!WheelSuspensionTravelSettings.IsFinite(dampingRatio) ||
                dampingRatio <= 0f || dampingRatio > 2f)
                throw new ArgumentOutOfRangeException(nameof(dampingRatio));

            var sprungMassPerWheel = rigidbodyMassKilograms / supportedWheelCount;
            var angularFrequency = 2f * Mathf.PI * naturalFrequencyHz;
            var springRate = sprungMassPerWheel * angularFrequency * angularFrequency;
            var damperRate = 2f * dampingRatio * sprungMassPerWheel * angularFrequency;
            return new WheelSuspensionCoefficients(springRate, damperRate);
        }

        /// <summary>Static sag of one corner under its share of the weight.</summary>
        public static float StaticCompressionMeters(
            float sprungMassPerWheelKilograms, float springRateNewtonsPerMeter)
        {
            if (!WheelSuspensionTravelSettings.IsFinite(sprungMassPerWheelKilograms) ||
                sprungMassPerWheelKilograms <= 0f)
                throw new ArgumentOutOfRangeException(nameof(sprungMassPerWheelKilograms));
            if (!WheelSuspensionTravelSettings.IsFinite(springRateNewtonsPerMeter) ||
                springRateNewtonsPerMeter <= 0f)
                throw new ArgumentOutOfRangeException(nameof(springRateNewtonsPerMeter));
            return sprungMassPerWheelKilograms * GravityMetersPerSecondSquared
                   / springRateNewtonsPerMeter;
        }

        /// <summary>
        /// Suspension force (N, pushing the wheel down / body up) for one
        /// corner. Compression is clamped to travel; past the bump-stop
        /// start a progressive (quadratic) extra rate ramps in so landing
        /// and kerb strikes firm up instead of bottoming out hard. Damper
        /// force uses the rebound scale while extending. The result is
        /// never negative: a damper cannot pull the tyre into the road.
        /// Non-finite samples read as unloaded/rest rather than NaN force.
        /// </summary>
        /// <param name="compressionMeters">0 = full droop, positive = compressed.</param>
        /// <param name="compressionVelocityMetersPerSecond">Positive = compressing.</param>
        public static float SuspensionForceNewtons(
            float compressionMeters,
            float compressionVelocityMetersPerSecond,
            WheelSuspensionCoefficients coefficients,
            WheelSuspensionTravelSettings settings)
        {
            if (!WheelSuspensionTravelSettings.IsFinite(coefficients.SpringRate) ||
                coefficients.SpringRate <= 0f)
                throw new ArgumentOutOfRangeException(nameof(coefficients));
            if (!WheelSuspensionTravelSettings.IsFinite(coefficients.DamperRate) ||
                coefficients.DamperRate < 0f)
                throw new ArgumentOutOfRangeException(nameof(coefficients));

            var compression = Mathf.Clamp(
                FiniteOrZero(compressionMeters), 0f, settings.MaxCompressionMeters);
            var velocity = FiniteOrZero(compressionVelocityMetersPerSecond);

            var springForce = coefficients.SpringRate * compression;

            var bumpStart = settings.BumpStopStartFraction * settings.MaxCompressionMeters;
            if (compression > bumpStart && settings.BumpStopStiffnessScale > 0f)
            {
                var intoBump = (compression - bumpStart) /
                               (settings.MaxCompressionMeters - bumpStart);
                springForce += coefficients.SpringRate * settings.BumpStopStiffnessScale
                               * intoBump * intoBump
                               * (settings.MaxCompressionMeters - bumpStart);
            }

            var damperRate = velocity >= 0f
                ? coefficients.DamperRate
                : coefficients.DamperRate * settings.ReboundDamperScale;
            var total = springForce + (damperRate * velocity);
            return Mathf.Max(0f, total);
        }

        private static float FiniteOrZero(float value)
        {
            return WheelSuspensionTravelSettings.IsFinite(value) ? value : 0f;
        }
    }
}
