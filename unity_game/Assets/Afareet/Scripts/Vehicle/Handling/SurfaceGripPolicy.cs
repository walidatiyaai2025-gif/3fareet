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
        Slippery = 5,
        /// <summary>
        /// Q1 shoulder: the 2.5 m usable strip between asphalt edge and
        /// guardrail face (9.5 m / 11.5 m RingRoad). Paved/rumble, so it
        /// must punish and warn (grip + drag + rumble) without bogging
        /// like sand: running wide and rejoining stays recoverable.
        /// Appended values only; existing serialized values never move.
        /// </summary>
        Shoulder = 6,
        /// <summary>Dirt/mud off-road: between gravel and sand.</summary>
        Dirt = 7
    }

    /// <summary>What the wheels throw up, per surface (presentation hook).</summary>
    public enum SurfaceSprayKind
    {
        None = 0,
        Water = 1,
        Dust = 2,
        Sand = 3,
        Gravel = 4
    }

    /// <summary>
    /// Distinct sound/vibration/spray hook per surface (NFS section 3:
    /// every surface gets its own sound, vibration, spray/dust and
    /// handling delta). Allocation-free readonly struct; SoundLoopKey is
    /// an interned constant the audio layer resolves (existing bank ids
    /// reused for wet/sand/gravel; shoulder/dirt/asphalt/slippery keys
    /// still need bank entries + consumer wiring outside this module).
    /// </summary>
    public readonly struct SurfacePresentation
    {
        public SurfacePresentation(
            string soundLoopKey,
            float vibrationIntensity01,
            float vibrationFrequencyHz,
            SurfaceSprayKind sprayKind,
            float sprayIntensity01)
        {
            SoundLoopKey = soundLoopKey;
            VibrationIntensity01 = vibrationIntensity01;
            VibrationFrequencyHz = vibrationFrequencyHz;
            SprayKind = sprayKind;
            SprayIntensity01 = sprayIntensity01;
        }

        public string SoundLoopKey { get; }
        public float VibrationIntensity01 { get; }
        public float VibrationFrequencyHz { get; }
        public SurfaceSprayKind SprayKind { get; }
        public float SprayIntensity01 { get; }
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
                case HandlingSurface.Shoulder:
                    // Rumble/paved shoulder: clear penalty + warning, but
                    // far from sand bog (drag 1.6 vs 6.5) so the Q1
                    // shoulder can be used and rejoined from at speed.
                    return new SurfaceResponse(0.82f, 0.90f, 0.88f, 0.92f, 0.45f, 1.6f, 0.35f);
                case HandlingSurface.Dirt:
                    return new SurfaceResponse(0.62f, 0.68f, 0.82f, 0.70f, 0.72f, 3.8f, 0.9f);
                default:
                    // Hot path: a corrupt/unknown enum cast degrades to
                    // neutral asphalt instead of throwing every physics
                    // tick. Authoring-time validation lives on the marker.
                    return new SurfaceResponse(1f, 1f, 1f, 1f, 0.35f, 0.4f, 0f);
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
                    return wetConditions
                        ? HandlingSurface.WetAsphalt
                        : HandlingSurface.Asphalt;
            }
        }

        /// <summary>True for every authored surface value (no Enum.IsDefined alloc).</summary>
        public static bool IsKnownSurface(HandlingSurface surface)
        {
            switch (surface)
            {
                case HandlingSurface.Asphalt:
                case HandlingSurface.WetAsphalt:
                case HandlingSurface.Sand:
                case HandlingSurface.Gravel:
                case HandlingSurface.BoostPad:
                case HandlingSurface.Slippery:
                case HandlingSurface.Shoulder:
                case HandlingSurface.Dirt:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Coarse legacy kind for existing sound/haptics/VFX consumers:
        /// shoulder/dirt/gravel/sand read as off-road (rumble + dust),
        /// wet reads as slippery (wet loop), so finer handling surfaces
        /// still trigger the already-wired presentation paths.
        /// </summary>
        public static ArcadeSurfaceKind ToArcadeSurface(HandlingSurface surface)
        {
            switch (surface)
            {
                case HandlingSurface.BoostPad:
                    return ArcadeSurfaceKind.Boost;
                case HandlingSurface.WetAsphalt:
                case HandlingSurface.Slippery:
                    return ArcadeSurfaceKind.Slippery;
                case HandlingSurface.Sand:
                case HandlingSurface.Gravel:
                case HandlingSurface.Shoulder:
                case HandlingSurface.Dirt:
                    return ArcadeSurfaceKind.OffRoad;
                default:
                    return ArcadeSurfaceKind.Asphalt;
            }
        }

        /// <summary>Distinct sound/vibration/spray hook per surface.</summary>
        public static SurfacePresentation PresentationFor(HandlingSurface surface)
        {
            switch (surface)
            {
                case HandlingSurface.WetAsphalt:
                    return new SurfacePresentation(
                        "driving/surface_wet", 0.25f, 20f, SurfaceSprayKind.Water, 0.8f);
                case HandlingSurface.Sand:
                    return new SurfacePresentation(
                        "driving/surface_sand", 0.70f, 12f, SurfaceSprayKind.Sand, 1f);
                case HandlingSurface.Gravel:
                    return new SurfacePresentation(
                        "driving/surface_gravel", 0.60f, 18f, SurfaceSprayKind.Gravel, 0.7f);
                case HandlingSurface.BoostPad:
                    return new SurfacePresentation(
                        "driving/surface_boost", 0.35f, 24f, SurfaceSprayKind.Dust, 0.15f);
                case HandlingSurface.Slippery:
                    return new SurfacePresentation(
                        "driving/surface_slippery", 0.20f, 16f, SurfaceSprayKind.Water, 0.25f);
                case HandlingSurface.Shoulder:
                    // Rumble strip: strongest, fastest vibration of all
                    // surfaces -- the warning is the point.
                    return new SurfacePresentation(
                        "driving/surface_shoulder", 0.85f, 28f, SurfaceSprayKind.Gravel, 0.35f);
                case HandlingSurface.Dirt:
                    return new SurfacePresentation(
                        "driving/surface_dirt", 0.65f, 14f, SurfaceSprayKind.Dust, 0.9f);
                default:
                    return new SurfacePresentation(
                        "driving/surface_asphalt", 0.08f, 30f, SurfaceSprayKind.None, 0f);
            }
        }

        /// <summary>
        /// Presentation scaled by speed: silent/still parked, full by
        /// 14 m/s (same ramp the handling step uses for spray). Non-finite
        /// speed degrades to parked instead of NaN-poisoning emitters.
        /// </summary>
        public static SurfacePresentation PresentationAtSpeed(
            HandlingSurface surface, float speedMetersPerSecond)
        {
            var presentation = PresentationFor(surface);
            var scale = HandlingMath.InverseLerp(
                2f, 14f, Math.Abs(HandlingMath.FiniteOr(speedMetersPerSecond, 0f)));
            return new SurfacePresentation(
                presentation.SoundLoopKey,
                presentation.VibrationIntensity01 * scale,
                presentation.VibrationFrequencyHz,
                presentation.SprayKind,
                presentation.SprayIntensity01 * scale);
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
                Math.Abs(HandlingMath.FiniteOr(speedMetersPerSecond, 0f)));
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
            // Non-finite fields degrade to neutral per-field instead of
            // NaN-poisoning grip for the rest of the blend (state is
            // carried across ticks by the handling step).
            return new SurfaceResponse(
                Math.Max(0f, HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.GripMultiplier, 1f),
                    HandlingMath.FiniteOr(to.GripMultiplier, 1f), k)),
                Math.Max(0f, HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.AccelerationMultiplier, 1f),
                    HandlingMath.FiniteOr(to.AccelerationMultiplier, 1f), k)),
                Math.Max(0f, HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.BrakeMultiplier, 1f),
                    HandlingMath.FiniteOr(to.BrakeMultiplier, 1f), k)),
                Math.Max(0f, HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.SteeringMultiplier, 1f),
                    HandlingMath.FiniteOr(to.SteeringMultiplier, 1f), k)),
                HandlingMath.Clamp01(HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.DriftEase, 0f),
                    HandlingMath.FiniteOr(to.DriftEase, 0f), k)),
                Math.Max(0f, HandlingMath.Lerp(
                    HandlingMath.FiniteOr(
                        from.RollingDragMetersPerSecondSquared, 0f),
                    HandlingMath.FiniteOr(
                        to.RollingDragMetersPerSecondSquared, 0f), k)),
                HandlingMath.Clamp01(HandlingMath.Lerp(
                    HandlingMath.FiniteOr(from.SprayIntensity, 0f),
                    HandlingMath.FiniteOr(to.SprayIntensity, 0f), k)));
        }

        /// <summary>Advances a surface-blend factor toward the new surface.</summary>
        public static float AdvanceBlend(float currentBlend, float deltaTime)
        {
            var current = HandlingMath.Clamp01(
                HandlingMath.FiniteOr(currentBlend, 0f));
            // NaN dt must hold the blend, not reset it to 0 (grip snap);
            // infinite dt completes it.
            if (float.IsNaN(deltaTime) || deltaTime <= 0f)
                return current;
            if (float.IsPositiveInfinity(deltaTime))
                return 1f;
            return HandlingMath.Clamp01(current + (deltaTime / SurfaceBlendSeconds));
        }
    }
}
