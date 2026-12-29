using System;

namespace Afareet.Vehicle.Handling
{
    /// <summary>
    /// Normalised tyre loads (shares of total vehicle weight, summing to 1)
    /// plus the body pitch/roll the presentation layer should show.
    /// </summary>
    public readonly struct AxleLoads
    {
        public AxleLoads(
            float frontAxleShare,
            float rearAxleShare,
            float leftShare,
            float rightShare,
            float pitchDegrees,
            float rollDegrees)
        {
            FrontAxleShare = frontAxleShare;
            RearAxleShare = rearAxleShare;
            LeftShare = leftShare;
            RightShare = rightShare;
            PitchDegrees = pitchDegrees;
            RollDegrees = rollDegrees;
        }

        public float FrontAxleShare { get; }
        public float RearAxleShare { get; }
        public float LeftShare { get; }
        public float RightShare { get; }
        /// <summary>Positive = nose dives (braking). Presentation only.</summary>
        public float PitchDegrees { get; }
        /// <summary>Positive = body rolls right (cornering left). Presentation only.</summary>
        public float RollDegrees { get; }

        /// <summary>Per-corner share; front-left etc. derived from axle/side shares.</summary>
        public float CornerShare(bool front, bool left)
        {
            var axle = front ? FrontAxleShare : RearAxleShare;
            var side = left ? LeftShare : RightShare;
            // Multiplicative split: corners sum to (F+R)*(L+R) = 1 with
            // both marginals exact, and a corner can never go negative
            // under combined braking+cornering (the additive split reached
            // -0.13 at the axle/side clamps, i.e. a tyre pulling down).
            return axle * side;
        }
    }

    /// <summary>
    /// Longitudinal/lateral load transfer from first principles:
    /// transfer share = acceleration * cgHeight / (gravity * wheelbase)
    /// longitudinally, and /(gravity * trackWidth) laterally. This is what
    /// makes braking bite (front loads up), acceleration squat (rear loads
    /// up, better launch traction) and cornering unload the inside tyres.
    /// </summary>
    public static class WeightTransferPolicy
    {
        public const float GravityMetersPerSecondSquared = 9.81f;

        /// <summary>
        /// Arcade accelerations run at 2-3g, where the raw physics transfer
        /// would pin an axle at its clamp permanently. Scaling the transfer
        /// keeps the direction and feel of load shift readable across the
        /// whole driving range instead of saturating.
        /// </summary>
        public const float ArcadeTransferScale = 0.38f;

        /// <summary>Axle share is clamped so a tyre never fully unloads in arcade play.</summary>
        public const float MinAxleShare = 0.12f;
        public const float MaxAxleShare = 0.88f;
        public const float MaxPitchDegrees = 4.5f;
        public const float MaxRollDegrees = 6f;

        /// <param name="longitudinalAcceleration">+ accelerating, - braking (m/s^2).</param>
        /// <param name="lateralAcceleration">+ accelerating toward car's right (m/s^2).</param>
        public static AxleLoads ComputeLoads(
            CarClassTuningProfile profile,
            float longitudinalAcceleration,
            float lateralAcceleration)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            // A dropped/NaN acceleration sample must read as "no transfer",
            // not pin an axle at MinAxleShare for a frame.
            longitudinalAcceleration = HandlingMath.FiniteOr(longitudinalAcceleration, 0f);
            lateralAcceleration = HandlingMath.FiniteOr(lateralAcceleration, 0f);

            var longitudinalTransfer =
                ArcadeTransferScale * longitudinalAcceleration
                * profile.CenterOfGravityHeightMeters /
                (GravityMetersPerSecondSquared * profile.WheelbaseMeters);
            // Accelerating shifts load rearward: front share drops.
            var frontShare = HandlingMath.Clamp(
                profile.StaticFrontLoadShare - longitudinalTransfer,
                MinAxleShare,
                MaxAxleShare);

            var lateralTransfer =
                ArcadeTransferScale * lateralAcceleration
                * profile.CenterOfGravityHeightMeters /
                (GravityMetersPerSecondSquared * profile.TrackWidthMeters);
            // Cornering right (lateral accel to the right) loads the left side.
            var leftShare = HandlingMath.Clamp(
                0.5f + lateralTransfer,
                MinAxleShare,
                MaxAxleShare);

            // Presentation: pitch follows longitudinal transfer, roll follows
            // lateral transfer, both saturating so kerb strikes don't flip
            // the visual body.
            // Soft saturation: small inputs keep the tuned slope, large
            // ones ease into the cap with no visible kink at the limit.
            var pitch = HandlingMath.SoftClamp(
                -longitudinalAcceleration * 0.14f, MaxPitchDegrees);
            var roll = HandlingMath.SoftClamp(
                lateralAcceleration * 0.30f, MaxRollDegrees);

            return new AxleLoads(
                frontShare,
                1f - frontShare,
                leftShare,
                1f - leftShare,
                pitch,
                roll);
        }

        /// <summary>
        /// Tyre load sensitivity: doubling load gives less than double grip.
        /// Returns a grip multiplier for an axle carrying
        /// <paramref name="axleShare"/> of the weight vs its static share.
        /// Braking therefore helps turn-in, and a lifted inside axle loses
        /// more grip than the outside gains — the root of lift-off oversteer.
        /// </summary>
        public static float AxleGripScale(float axleShare, float staticShare)
        {
            if (!HandlingMath.IsFinite(staticShare) || staticShare <= 0f)
                throw new ArgumentOutOfRangeException(nameof(staticShare));
            var ratio = Math.Max(HandlingMath.FiniteOr(axleShare, staticShare), 0.01f)
                        / staticShare;
            // sqrt curve: +40% load -> about +18% grip.
            return HandlingMath.Clamp((float)Math.Sqrt(ratio), 0.55f, 1.45f);
        }

        /// <summary>
        /// Launch/brake traction scale from the driven/braking axle load.
        /// Rear-drive launch uses the rear share; braking uses the front.
        /// </summary>
        public static float LongitudinalTractionScale(
            CarClassTuningProfile profile,
            AxleLoads loads,
            bool accelerating)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return accelerating
                ? AxleGripScale(loads.RearAxleShare, 1f - profile.StaticFrontLoadShare)
                : AxleGripScale(loads.FrontAxleShare, profile.StaticFrontLoadShare);
        }

        /// <summary>
        /// Steering bite from front-axle load: trail-braking into a corner
        /// sharpens turn-in; accelerating out lightens the nose and pushes
        /// wide. Range is deliberately narrow (arcade, not simulation).
        /// </summary>
        public static float SteeringBiteScale(CarClassTuningProfile profile, AxleLoads loads)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var raw = AxleGripScale(loads.FrontAxleShare, profile.StaticFrontLoadShare);
            return HandlingMath.Clamp(0.85f + (0.15f * raw), 0.8f, 1.15f);
        }
    }
}
