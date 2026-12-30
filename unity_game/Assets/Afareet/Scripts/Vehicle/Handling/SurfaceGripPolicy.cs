using System;

namespace Afareet.Vehicle.Handling
{
    /// <summary>
    /// Driving surfaces the handling layer distinguishes. Finer than the
    /// existing <see cref="ArcadeSurfaceKind"/>: wet asphalt and sand are
    /// first-class because Cairo stages mix corniche tarmac, desert sand
    /// shoulders (Giza) and rain-slick downtown streets.
    /// </summary>
    public enum HandlingSurface
    {
        Asphalt = 0,
        WetAsphalt = 1,
        Sand = 2,
        Gravel = 3,
        BoostPad = 4,
        /// <summary>Painted lines, polished stone, oil: very low grip.</summary>
        Slippery = 5
    }

    /// <summary>Multipliers a surface applies to the car's base tuning.</summary>
    public readonly struct SurfaceResponse
    {
        public SurfaceResponse(
            float gripMultiplier,
            float accelerationMultiplier,
            float brakeMultiplier,
            float steeringMultiplier,
            float driftEase,
            float rollingDragMetersPerSecondSquared,
            float sprayIntensity)
        {
            GripMultiplier = gripMultiplier;
            AccelerationMultiplier = accelerationMultiplier;
            BrakeMultiplier = brakeMultiplier;
            SteeringMultiplier = steeringMultiplier;
            DriftEase = driftEase;
            RollingDragMetersPerSecondSquared = rollingDragMetersPerSecondSquared;
            SprayIntensity = sprayIntensity;
        }

        public float GripMultiplier { get; }
        public float AccelerationMultiplier { get; }
        public float BrakeMultiplier { get; }
        public float SteeringMultiplier { get; }
        /// <summary>0..1: how readily the rear steps out (wet/sand slide easily).</summary>
        public float DriftEase { get; }
        /// <summary>Constant deceleration from surface drag (sand bogs the car).</summary>
        public float RollingDragMetersPerSecondSquared { get; }
        /// <summary>0..1 presentation value for spray/dust emitters.</summary>
        public float SprayIntensity { get; }
    }

    public static class SurfaceGripPolicy
    {
        /// <summary>Above this speed on wet asphalt, aquaplaning fades grip.</summary>
        public const float AquaplaneStartMetersPerSecond = 38f;
        public const float AquaplaneFullMetersPerSecond = 58f;
        /// <summary>Grip multiplier floor at full aquaplane.</summary>
        public const float AquaplaneGripFloor = 0.55f;

        /// <summary>Seconds for grip to blend fully after crossing a surface edge.</summary>
        public const float SurfaceBlendSeconds = 0.35f;

        public static SurfaceResponse ResponseFor(HandlingSurface surface)
        {
            switch (surface)
            {
                case HandlingSurface.Asphalt:
                    return new SurfaceResponse(1f, 1f, 1f, 1f, 0.35f, 0.4f, 0f);
                case HandlingSurface.WetAsphalt:
                    // Longer braking, earlier slides, visible spray.
                    return new SurfaceResponse(0.68f, 0.88f, 0.72f, 0.85f, 0.75f, 0.7f, 0.8f);
                case HandlingSurface.Sand:
                    // Bogs down hard, steering goes vague, huge dust.
                    return new SurfaceResponse(0.55f, 0.58f, 0.85f, 0.62f, 0.65f, 6.5f, 1f);
                case HandlingSurface.Gravel:
                    return new SurfaceResponse(0.72f, 0.78f, 0.88f, 0.80f, 0.70f, 2.2f, 0.7f);
                case HandlingSurface.BoostPad:
                    return new SurfaceResponse(0.95f, 1.25f, 1f, 1f, 0.35f, 0.2f, 0.15f);
                case HandlingSurface.Slippery:
                    return new SurfaceResponse(0.40f, 0.70f, 0.55f, 0.70f, 0.90f, 0.3f, 0.25f);
                default:
                    throw new ArgumentOutOfRangeException(nameof(surface), surface, null);
            }
        }

        /// <summary>
        /// Maps the existing ground-sensor classification onto handling
        /// surfaces. <paramref name="wetConditions"/> is stage/weather state
        /// owned by the caller (rain event, wet stage variant).
        /// </summary>
        public static HandlingSurface FromArcadeSurface(ArcadeSurfaceKind kind, bool wetConditions)
        {
            switch (kind)
            {
                case ArcadeSurfaceKind.Asphalt:
                    return wetConditions ? HandlingSurface.WetAsphalt : HandlingSurface.Asphalt;
                case ArcadeSurfaceKind.OffRoad:
                    // Existing off-road zones are desert shoulders in the
                    // current stages; gravel remains available to markers
                    // that classify directly into HandlingSurface.
                    return HandlingSurface.Sand;
                case ArcadeSurfaceKind.Boost:
                    return HandlingSurface.BoostPad;
                case ArcadeSurfaceKind.Slippery:
                    return HandlingSurface.Slippery;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        /// <summary>
        /// Effective response at speed: wet grip fades further once
        /// aquaplaning starts; every other surface is speed-independent.
        /// </summary>
        public static SurfaceResponse ResponseAtSpeed(HandlingSurface surface, float speedMetersPerSecond)
        {
            var response = ResponseFor(surface);
            if (surface != HandlingSurface.WetAsphalt)
                return response;
            var aquaplane = HandlingMath.InverseLerp(
                AquaplaneStartMetersPerSecond,
                AquaplaneFullMetersPerSecond,
                Math.Abs(speedMetersPerSecond));
            var gripScale = HandlingMath.Lerp(1f, AquaplaneGripFloor, aquaplane);
            return new SurfaceResponse(
                response.GripMultiplier * gripScale,
                response.AccelerationMultiplier,
                response.BrakeMultiplier * HandlingMath.Lerp(1f, 0.8f, aquaplane),
                response.SteeringMultiplier * HandlingMath.Lerp(1f, 0.75f, aquaplane),
                HandlingMath.Clamp01(response.DriftEase + (0.2f * aquaplane)),
                response.RollingDragMetersPerSecondSquared,
                HandlingMath.Clamp01(response.SprayIntensity + (0.2f * aquaplane)));
        }

        /// <summary>
        /// Blends two responses so crossing asphalt→sand doesn't snap grip in
        /// one physics step. t is 0 at <paramref name="from"/>, 1 at
        /// <paramref name="to"/>.
        /// </summary>
        public static SurfaceResponse Blend(SurfaceResponse from, SurfaceResponse to, float t)
        {
            var k = HandlingMath.Clamp01(t);
            return new SurfaceResponse(
                HandlingMath.Lerp(from.GripMultiplier, to.GripMultiplier, k),
                HandlingMath.Lerp(from.AccelerationMultiplier, to.AccelerationMultiplier, k),
                HandlingMath.Lerp(from.BrakeMultiplier, to.BrakeMultiplier, k),
                HandlingMath.Lerp(from.SteeringMultiplier, to.SteeringMultiplier, k),
                HandlingMath.Lerp(from.DriftEase, to.DriftEase, k),
                HandlingMath.Lerp(
                    from.RollingDragMetersPerSecondSquared,
                    to.RollingDragMetersPerSecondSquared,
                    k),
                HandlingMath.Lerp(from.SprayIntensity, to.SprayIntensity, k));
        }

        /// <summary>Advances a surface-blend factor toward the new surface.</summary>
        public static float AdvanceBlend(float currentBlend, float deltaTime)
        {
            if (deltaTime <= 0f)
                return HandlingMath.Clamp01(currentBlend);
            return HandlingMath.Clamp01(currentBlend + (deltaTime / SurfaceBlendSeconds));
        }
    }
}
