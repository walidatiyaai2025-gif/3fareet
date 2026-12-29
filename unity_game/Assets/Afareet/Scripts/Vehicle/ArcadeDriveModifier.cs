using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// External drive scaling (power-ups, handicaps, assists). Every
    /// multiplier is validated finite and within
    /// [<see cref="MinimumMultiplier"/>, <see cref="MaximumMultiplier"/>]
    /// at construction; <see cref="Compose"/> re-clamps the product so
    /// stacked effects can never escape that envelope.
    /// <see cref="NitroForceMultiplier"/> scales nitro force only (not
    /// tank, consumption or top-speed ceiling) so a boost power-up
    /// punches harder without also stretching the tank.
    /// </summary>
    public readonly struct ArcadeDriveModifier
    {
        public const double MinimumMultiplier = .25d;
        public const double MaximumMultiplier = 2d;

        private readonly bool initialized;

        public double AccelerationMultiplier { get; }
        public double MaxSpeedMultiplier { get; }
        public double SteeringAuthorityMultiplier { get; }
        public double GripMultiplier { get; }
        /// <summary>Scales nitro force only; 1 for modifiers built without it.</summary>
        public double NitroForceMultiplier { get; }
        public bool IsValid => initialized;

        public bool IsNeutral =>
            initialized &&
            ApproximatelyOne(AccelerationMultiplier) &&
            ApproximatelyOne(MaxSpeedMultiplier) &&
            ApproximatelyOne(SteeringAuthorityMultiplier) &&
            ApproximatelyOne(GripMultiplier) &&
            ApproximatelyOne(NitroForceMultiplier);

        public ArcadeDriveModifier(
            double accelerationMultiplier,
            double maxSpeedMultiplier,
            double steeringAuthorityMultiplier,
            double gripMultiplier)
            : this(
                accelerationMultiplier,
                maxSpeedMultiplier,
                steeringAuthorityMultiplier,
                gripMultiplier,
                1d)
        {
        }

        public ArcadeDriveModifier(
            double accelerationMultiplier,
            double maxSpeedMultiplier,
            double steeringAuthorityMultiplier,
            double gripMultiplier,
            double nitroForceMultiplier)
        {
            ValidateMultiplier(accelerationMultiplier, nameof(accelerationMultiplier));
            ValidateMultiplier(maxSpeedMultiplier, nameof(maxSpeedMultiplier));
            ValidateMultiplier(steeringAuthorityMultiplier, nameof(steeringAuthorityMultiplier));
            ValidateMultiplier(gripMultiplier, nameof(gripMultiplier));
            ValidateMultiplier(nitroForceMultiplier, nameof(nitroForceMultiplier));

            AccelerationMultiplier = accelerationMultiplier;
            MaxSpeedMultiplier = maxSpeedMultiplier;
            SteeringAuthorityMultiplier = steeringAuthorityMultiplier;
            GripMultiplier = gripMultiplier;
            NitroForceMultiplier = nitroForceMultiplier;
            initialized = true;
        }

        public static ArcadeDriveModifier Neutral()
        {
            return new ArcadeDriveModifier(1d, 1d, 1d, 1d, 1d);
        }

        /// <summary>Same modifier with a different nitro-force scale.</summary>
        public ArcadeDriveModifier WithNitroForceMultiplier(double nitroForceMultiplier)
        {
            ValidateInitialized(this, nameof(ArcadeDriveModifier));
            return new ArcadeDriveModifier(
                AccelerationMultiplier,
                MaxSpeedMultiplier,
                SteeringAuthorityMultiplier,
                GripMultiplier,
                nitroForceMultiplier);
        }

        /// <summary>
        /// Stack two external effects multiplicatively, clamping each
        /// product back into the validated envelope.
        /// </summary>
        public ArcadeDriveModifier Compose(ArcadeDriveModifier other)
        {
            ValidateInitialized(this, nameof(ArcadeDriveModifier));
            ValidateInitialized(other, nameof(other));
            return new ArcadeDriveModifier(
                ClampProduct(AccelerationMultiplier, other.AccelerationMultiplier),
                ClampProduct(MaxSpeedMultiplier, other.MaxSpeedMultiplier),
                ClampProduct(SteeringAuthorityMultiplier, other.SteeringAuthorityMultiplier),
                ClampProduct(GripMultiplier, other.GripMultiplier),
                ClampProduct(NitroForceMultiplier, other.NitroForceMultiplier));
        }

        public static void ValidateInitialized(ArcadeDriveModifier modifier, string paramName)
        {
            if (!modifier.initialized)
            {
                throw new ArgumentException("Drive modifier must be created through its validated constructor.", paramName);
            }
        }

        private static void ValidateMultiplier(double value, string paramName)
        {
            if (double.IsNaN(value) ||
                double.IsInfinity(value) ||
                value < MinimumMultiplier ||
                value > MaximumMultiplier)
            {
                throw new ArgumentOutOfRangeException(
                    paramName,
                    $"Drive multiplier must be finite and within [{MinimumMultiplier}, {MaximumMultiplier}].");
            }
        }

        private static double ClampProduct(double left, double right)
        {
            return Math.Max(MinimumMultiplier, Math.Min(MaximumMultiplier, left * right));
        }

        private static bool ApproximatelyOne(double value)
        {
            return Math.Abs(value - 1d) <= .0000001d;
        }
    }
}
