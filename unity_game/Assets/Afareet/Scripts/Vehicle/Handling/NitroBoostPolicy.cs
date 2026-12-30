using System;

namespace Afareet.Vehicle.Handling
{
    public enum NitroPhase
    {
        Ready = 0,
        Active = 1,
        /// <summary>Just emptied/released; brief lockout before refill resumes.</summary>
        Cooldown = 2
    }

    public struct NitroState
    {
        public NitroPhase Phase;
        /// <summary>0..1 tank.</summary>
        public float Energy;
        public float CooldownRemainingSeconds;
        /// <summary>0..1 ramp of boost force/FOV so activation punches, not snaps.</summary>
        public float BoostBlend;

        public static NitroState Full()
        {
            return new NitroState { Phase = NitroPhase.Ready, Energy = 1f, BoostBlend = 0f };
        }
    }

    public readonly struct NitroStepResult
    {
        public NitroStepResult(
            NitroState state,
            float forceMetersPerSecondSquared,
            float topSpeedMultiplier,
            float fovDeltaDegrees,
            float shakeAmplitude,
            float exhaustIntensity,
            bool justStarted,
            bool justEnded)
        {
            State = state;
            ForceMetersPerSecondSquared = forceMetersPerSecondSquared;
            TopSpeedMultiplier = topSpeedMultiplier;
            FovDeltaDegrees = fovDeltaDegrees;
            ShakeAmplitude = shakeAmplitude;
            ExhaustIntensity = exhaustIntensity;
            JustStarted = justStarted;
            JustEnded = justEnded;
        }

        public NitroState State { get; }
        public float ForceMetersPerSecondSquared { get; }
        public float TopSpeedMultiplier { get; }
        /// <summary>
        /// Presentation hook: degrees to ADD to camera FOV. Camera/post
        /// ownership stays with the camera layer; this is only a value.
        /// </summary>
        public float FovDeltaDegrees { get; }
        /// <summary>Presentation hook: 0..1 camera shake amount.</summary>
        public float ShakeAmplitude { get; }
        /// <summary>Presentation hook: 0..1 exhaust flame/trail intensity.</summary>
        public float ExhaustIntensity { get; }
        public bool JustStarted { get; }
        public bool JustEnded { get; }
        public bool IsActive => State.Phase == NitroPhase.Active;
    }

    /// <summary>
    /// Nitro boost: tank, activation rules, force curve and the
    /// presentation values (FOV kick, shake, exhaust) as plain numbers.
    /// Refill comes from driving well — drifting, near misses and clean
    /// sections feed <paramref name="bonusRefillPerSecond"/>-style inputs
    /// via <see cref="Step"/>'s refillBonus parameter — plus a slow base
    /// refill so the tank is never permanently dead.
    /// </summary>
    public static class NitroBoostPolicy
    {
        public const float MinimumActivationEnergy = 0.12f;
        public const float MinimumActivationSpeedMetersPerSecond = 6f;
        public const float CooldownSeconds = 0.8f;
        public const float BoostRampInPerSecond = 4.5f;
        public const float BoostRampOutPerSecond = 3f;
        public const float MaxFovDeltaDegrees = 9f;
        public const float MaxShakeAmplitude = 0.35f;
        /// <summary>Force is softer off the line, full once rolling.</summary>
        public const float LowSpeedForceScale = 0.65f;
        public const float FullForceSpeedRatio = 0.45f;

        /// <param name="refillBonusPerSecond">
        /// Extra energy/second earned this step (drift, near miss, airtime).
        /// Ignored while boosting.
        /// </param>
        /// <param name="grounded">Nitro does not fire mid-air.</param>
        public static NitroStepResult Step(
            NitroState state,
            CarClassTuningProfile profile,
            bool boostRequested,
            bool grounded,
            float forwardSpeedMetersPerSecond,
            float refillBonusPerSecond,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            state.Energy = HandlingMath.Clamp01(state.Energy);
            if (deltaTime <= 0f)
                return Result(state, profile, forwardSpeedMetersPerSecond, false, false);

            var justStarted = false;
            var justEnded = false;
            var speed = Math.Abs(forwardSpeedMetersPerSecond);

            if (state.Phase == NitroPhase.Cooldown)
            {
                state.CooldownRemainingSeconds -= deltaTime;
                if (state.CooldownRemainingSeconds <= 0f)
                {
                    state.CooldownRemainingSeconds = 0f;
                    state.Phase = NitroPhase.Ready;
                }
            }

            if (state.Phase == NitroPhase.Ready
                && boostRequested
                && grounded
                && state.Energy >= MinimumActivationEnergy
                && speed >= MinimumActivationSpeedMetersPerSecond)
            {
                state.Phase = NitroPhase.Active;
                justStarted = true;
            }

            if (state.Phase == NitroPhase.Active)
            {
                state.Energy -= profile.NitroConsumptionPerSecond * deltaTime;
                if (!boostRequested || state.Energy <= 0f || !grounded)
                {
                    state.Energy = Math.Max(state.Energy, 0f);
                    state.Phase = NitroPhase.Cooldown;
                    state.CooldownRemainingSeconds = CooldownSeconds;
                    justEnded = true;
                }
            }
            else if (state.Phase == NitroPhase.Ready)
            {
                var refill = profile.NitroRefillPerSecond + Math.Max(refillBonusPerSecond, 0f);
                state.Energy = HandlingMath.Clamp01(state.Energy + (refill * deltaTime));
            }

            var blendTarget = state.Phase == NitroPhase.Active ? 1f : 0f;
            var blendRate = blendTarget > state.BoostBlend
                ? BoostRampInPerSecond
                : BoostRampOutPerSecond;
            state.BoostBlend = HandlingMath.MoveTowards(
                state.BoostBlend, blendTarget, blendRate * deltaTime);

            return Result(state, profile, forwardSpeedMetersPerSecond, justStarted, justEnded);
        }

        private static NitroStepResult Result(
            NitroState state,
            CarClassTuningProfile profile,
            float forwardSpeedMetersPerSecond,
            bool justStarted,
            bool justEnded)
        {
            var blend = HandlingMath.Clamp01(state.BoostBlend);
            var speedRatio = profile.MaxSpeedMetersPerSecond <= 0f
                ? 0f
                : Math.Abs(forwardSpeedMetersPerSecond) / profile.MaxSpeedMetersPerSecond;
            var forceScale = HandlingMath.Lerp(
                LowSpeedForceScale,
                1f,
                HandlingMath.InverseLerp(0f, FullForceSpeedRatio, speedRatio));
            var force = state.Phase == NitroPhase.Active
                ? profile.NitroForceMetersPerSecondSquared * forceScale * blend
                : 0f;
            return new NitroStepResult(
                state,
                force,
                HandlingMath.Lerp(1f, profile.NitroTopSpeedMultiplier, blend),
                MaxFovDeltaDegrees * blend,
                MaxShakeAmplitude * blend,
                blend,
                justStarted,
                justEnded);
        }

        /// <summary>Refill earned by a drift step, energy/second.</summary>
        public static float DriftRefillPerSecond(float driftScoreRatePerSecond)
        {
            // A strong sustained drift (score rate ~600) refills about
            // 0.09/s on top of base refill: roughly 4s of drifting earns
            // 1.5s of boost. Capped so one endless slide can't farm forever.
            return HandlingMath.Clamp(driftScoreRatePerSecond * 0.00015f, 0f, 0.10f);
        }

        /// <summary>Instant refill for a near miss / clean overtake, 0..1 energy.</summary>
        public static float NearMissRefill(float closeness01)
        {
            return HandlingMath.Lerp(0.02f, 0.07f, HandlingMath.Clamp01(closeness01));
        }
    }
}
