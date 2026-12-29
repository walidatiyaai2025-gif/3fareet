using System;

namespace Afareet.Vehicle.Handling
{
    public enum ImpactKind
    {
        None = 0,
        /// <summary>Low-speed touch; leave physics alone.</summary>
        Nudge = 1,
        /// <summary>Glancing wall contact: sparks, small scrub, keep driving.</summary>
        Scrape = 2,
        /// <summary>Steeper scrape: real speed loss and a yaw shove.</summary>
        HardScrape = 3,
        /// <summary>Heavy hit: big scrub, shake, brief control loss.</summary>
        Crash = 4,
        /// <summary>Near head-on at speed: worst case, nitro interrupted.</summary>
        HeadOnCrash = 5
    }

    /// <summary>What was hit. Traffic is solid but forgiving (Q2 §3):
    /// higher retention, no control lock, capped yaw. Rival shoves are
    /// firmer but still yaw-capped so contact never instant-spins.</summary>
    public enum ImpactTargetKind
    {
        Wall = 0,
        RivalVehicle = 1,
        TrafficVehicle = 2
    }

    public readonly struct ImpactResult
    {
        public ImpactResult(
            ImpactKind kind,
            float closingSpeedMetersPerSecond,
            float impactAngleDegrees,
            float speedRetention,
            float yawKickDegreesPerSecond,
            float shakeAmplitude,
            float sparkIntensity,
            float controlLockSeconds,
            bool interruptsNitro)
        {
            Kind = kind;
            ClosingSpeedMetersPerSecond = closingSpeedMetersPerSecond;
            ImpactAngleDegrees = impactAngleDegrees;
            SpeedRetention = speedRetention;
            YawKickDegreesPerSecond = yawKickDegreesPerSecond;
            ShakeAmplitude = shakeAmplitude;
            SparkIntensity = sparkIntensity;
            ControlLockSeconds = controlLockSeconds;
            InterruptsNitro = interruptsNitro;
        }

        public ImpactKind Kind { get; }
        /// <summary>Speed component directed into the obstacle.</summary>
        public float ClosingSpeedMetersPerSecond { get; }
        /// <summary>0 = parallel scrape along the wall, 90 = dead head-on.</summary>
        public float ImpactAngleDegrees { get; }
        /// <summary>Fraction of pre-impact planar speed the car should keep.</summary>
        public float SpeedRetention { get; }
        /// <summary>Signed yaw shove away from the obstacle.</summary>
        public float YawKickDegreesPerSecond { get; }
        /// <summary>Presentation hooks, 0..1.</summary>
        public float ShakeAmplitude { get; }
        public float SparkIntensity { get; }
        public float ControlLockSeconds { get; }
        public bool InterruptsNitro { get; }
        public bool IsCrash => Kind == ImpactKind.Crash || Kind == ImpactKind.HeadOnCrash;
        public bool IsScrape => Kind == ImpactKind.Scrape || Kind == ImpactKind.HardScrape;
        /// <summary>Sparks hook: scrapes spark even at low closing speed
        /// (fast graze), which the old >=7 m/s impact event never fired.</summary>
        public bool ShouldEmitSparks => IsScrape && SparkIntensity > 0.05f;
    }

    /// <summary>
    /// Wall scrape vs crash distinction. The existing CollisionSlidePolicy
    /// owns the velocity deflection; this policy classifies the hit from
    /// pre-impact velocity + contact normal so gameplay/presentation can
    /// react proportionally: a graze along a Corniche barrier must never
    /// feel like a head-on into a Downtown building, and vice versa.
    /// </summary>
    public static class ImpactClassificationPolicy
    {
        public const float NudgeClosingSpeed = 2.5f;
        public const float ScrapeMaxAngleDegrees = 22f;
        public const float HardScrapeMaxAngleDegrees = 42f;
        public const float HeadOnMinAngleDegrees = 68f;
        public const float CrashClosingSpeed = 13f;
        public const float HeadOnClosingSpeed = 9f;

        /// <param name="velocityX">Pre-impact planar velocity (world X/Z).</param>
        /// <param name="normalX">Contact normal pointing AWAY from obstacle.</param>
        public static ImpactResult Classify(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ) =>
            Classify(velocityX, velocityZ, normalX, normalZ, ImpactTargetKind.Wall);

        public static ImpactResult Classify(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ,
            ImpactTargetKind target)
        {
            var result = ClassifyWall(velocityX, velocityZ, normalX, normalZ);
            if (target == ImpactTargetKind.Wall || result.Kind == ImpactKind.None)
                return result;
            var traffic = target == ImpactTargetKind.TrafficVehicle;
            return new ImpactResult(
                result.Kind,
                result.ClosingSpeedMetersPerSecond,
                result.ImpactAngleDegrees,
                // Forgiving traffic: keep more speed; rival: same floor.
                Math.Min(result.SpeedRetention + (traffic ? 0.10f : 0.03f), 0.97f),
                // Yaw caps: contact shoves, never instant-spins.
                HandlingMath.Clamp(
                    result.YawKickDegreesPerSecond,
                    traffic ? -18f : -30f, traffic ? 18f : 30f),
                result.ShakeAmplitude * (traffic ? 0.5f : 0.8f),
                result.SparkIntensity * (traffic ? 0.4f : 0.7f),
                traffic ? 0f : result.ControlLockSeconds * 0.6f,
                !traffic && result.InterruptsNitro);
        }

        private static ImpactResult ClassifyWall(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ)
        {
            if (float.IsNaN(velocityX) || float.IsNaN(velocityZ) ||
                float.IsNaN(normalX) || float.IsNaN(normalZ) ||
                float.IsInfinity(velocityX) || float.IsInfinity(velocityZ) ||
                float.IsInfinity(normalX) || float.IsInfinity(normalZ))
                return None(0f, 0f);
            var speed = (float)Math.Sqrt((velocityX * velocityX) + (velocityZ * velocityZ));
            var normalLength = (float)Math.Sqrt((normalX * normalX) + (normalZ * normalZ));
            if (speed <= HandlingMath.Epsilon || normalLength <= HandlingMath.Epsilon)
                return None(0f, 0f);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;
            var normalSpeed = (velocityX * nx) + (velocityZ * nz);
            var closing = Math.Max(-normalSpeed, 0f);
            if (closing <= 0.01f)
                return None(0f, 0f);

            // Angle between velocity and the wall surface: 0 parallel, 90 head-on.
            var angle = HandlingMath.RadiansToDegrees(
                (float)Math.Asin(HandlingMath.Clamp01(closing / speed)));

            if (closing < NudgeClosingSpeed && speed < 8f)
            {
                return new ImpactResult(
                    ImpactKind.Nudge, closing, angle,
                    0.97f, 0f, 0.05f, 0.1f, 0f, false);
            }

            // Tangential direction sign decides which way the nose is shoved:
            // hitting with the wall on the car's left kicks yaw right, etc.
            // Cross product (velocity x normal) Y component gives the side.
            var side = HandlingMath.Sign((velocityZ * nx) - (velocityX * nz));

            if (angle >= HeadOnMinAngleDegrees && closing >= HeadOnClosingSpeed)
            {
                return new ImpactResult(
                    ImpactKind.HeadOnCrash, closing, angle,
                    Retention(0.42f, closing), side * 55f,
                    1f, 0.7f, 0.55f, true);
            }

            if (closing >= CrashClosingSpeed || angle >= 55f)
            {
                return new ImpactResult(
                    ImpactKind.Crash, closing, angle,
                    Retention(0.55f, closing), side * 42f,
                    0.8f, 0.85f, 0.35f, true);
            }

            if (angle > HardScrapeMaxAngleDegrees || closing >= 8f)
            {
                return new ImpactResult(
                    ImpactKind.HardScrape, closing, angle,
                    Retention(0.74f, closing), side * 26f,
                    0.45f, 1f, 0.08f, false);
            }

            if (angle > ScrapeMaxAngleDegrees || closing >= 4f)
            {
                return new ImpactResult(
                    ImpactKind.Scrape, closing, angle,
                    angle <= ScrapeMaxAngleDegrees ? 0.925f : Retention(0.88f, closing), side * 12f,
                    0.22f, 0.8f, 0f, false);
            }

            // Fast but nearly parallel: the classic barrier graze. Sparks
            // scale with speed, speed barely bleeds.
            var grazeSpark = HandlingMath.Clamp01(speed / 45f);
            return new ImpactResult(
                ImpactKind.Scrape, closing, angle,
                0.96f, side * 6f, 0.12f, grazeSpark, 0f, false);
        }

        private static float Retention(float baseRetention, float closingSpeed)
        {
            // Faster closing = proportionally worse, with a floor so the
            // car always keeps rolling (never the old speed-to-zero bug).
            var extra = HandlingMath.Clamp01((closingSpeed - 8f) / 30f) * 0.12f;
            // Floor matches CollisionSlidePolicy.MinimumRetainedSpeedRatio:
            // classification must not promise a slower outcome than the
            // slide policy actually delivers (never stop/stuck).
            return Math.Max(baseRetention - extra, 0.38f);
        }

        private static ImpactResult None(float closing, float angle)
        {
            return new ImpactResult(
                ImpactKind.None, closing, angle, 1f, 0f, 0f, 0f, 0f, false);
        }
    }
}
