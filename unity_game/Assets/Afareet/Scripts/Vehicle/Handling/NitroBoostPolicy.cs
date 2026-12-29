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
        /// <summary>
        /// Anti-farm lockout after a granted near miss, seconds. Ticked by
        /// <see cref="NitroBoostPolicy.Step"/>; default 0 keeps old saves
        /// and freshly built states grant-eligible.
        /// </summary>
        public float NearMissCooldownRemainingSeconds;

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
            : this(
                state,
                forceMetersPerSecondSquared,
                topSpeedMultiplier,
                fovDeltaDegrees,
                shakeAmplitude,
                exhaustIntensity,
                exhaustIntensity,
                1f + (NitroBoostPolicy.MaxAudioPitchRise * HandlingMath.Clamp01(exhaustIntensity)),
                exhaustIntensity,
                justStarted,
                justEnded)
        {
        }

        public NitroStepResult(
            NitroState state,
            float forceMetersPerSecondSquared,
            float topSpeedMultiplier,
            float fovDeltaDegrees,
            float shakeAmplitude,
            float exhaustIntensity,
            float audioIntensity,
            float audioPitchScale,
            float lightStreakIntensity,
            bool justStarted,
            bool justEnded)
        {
            State = state;
            ForceMetersPerSecondSquared = forceMetersPerSecondSquared;
            TopSpeedMultiplier = topSpeedMultiplier;
            FovDeltaDegrees = fovDeltaDegrees;
            ShakeAmplitude = shakeAmplitude;
            ExhaustIntensity = exhaustIntensity;
            AudioIntensity = audioIntensity;
            AudioPitchScale = audioPitchScale;
            LightStreakIntensity = lightStreakIntensity;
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
        /// <summary>
        /// Presentation hook: 0..1 nitro audio layer gain (whoosh/rise).
        /// Audio ownership stays with the audio layer; this is only a value.
        /// </summary>
        public float AudioIntensity { get; }
        /// <summary>
        /// Presentation hook: engine/nitro pitch multiplier, 1 at rest
        /// rising to 1 + <see cref="NitroBoostPolicy.MaxAudioPitchRise"/>
        /// at full blend, so the audio rise tracks the force ramp.
        /// </summary>
        public float AudioPitchScale { get; }
        /// <summary>
        /// Presentation hook: 0..1 light-streak / speed-line intensity.
        /// Post ownership stays with the camera/post layer; value only.
        /// </summary>
        public float LightStreakIntensity { get; }
        public bool JustStarted { get; }
        public bool JustEnded { get; }
        public bool IsActive => State.Phase == NitroPhase.Active;
    }

    /// <summary>
    /// Per-step meter income signals, already measured by the caller
    /// (drift model, contact timer, opponent proximity). Feed through
    /// <see cref="NitroBoostPolicy.BonusRefillPerSecond"/> so every source
    /// is capped individually and in total — stacking sources can never
    /// farm faster than <see cref="NitroBoostPolicy.MaxBonusRefillPerSecond"/>.
    /// Instant grants (near miss, airtime) go through
    /// <see cref="NitroBoostPolicy.GrantNearMiss"/> /
    /// <see cref="NitroBoostPolicy.GrantInstantRefill"/> instead.
    /// </summary>
    public readonly struct NitroMeterSources
    {
        public NitroMeterSources(
            float driftScoreRatePerSecond,
            float cleanRefillPerSecond,
            float draftingStrength01)
        {
            DriftScoreRatePerSecond = driftScoreRatePerSecond;
            CleanRefillPerSecond = cleanRefillPerSecond;
            DraftingStrength01 = draftingStrength01;
        }

        /// <summary>DriftModelPolicy score rate this step, 0 when not drifting.</summary>
        public float DriftScoreRatePerSecond { get; }
        /// <summary>From <see cref="NitroBoostPolicy.CleanRacingRefillPerSecond"/>.</summary>
        public float CleanRefillPerSecond { get; }
        /// <summary>From <see cref="NitroBoostPolicy.DraftingStrength"/>, 0..1.</summary>
        public float DraftingStrength01 { get; }

        public static NitroMeterSources None => new NitroMeterSources(0f, 0f, 0f);
    }

    /// <summary>
    /// Nitro/Spirit boost (NFS §3): tank, activation rules, real
    /// longitudinal force curve, and the presentation values (FOV kick,
    /// shake, exhaust flame, audio rise, light streaks) as plain numbers
    /// for the camera/audio/VFX layers to consume — hooks only, no
    /// presentation ownership here.
    ///
    /// Meter income, all data-driven from the constants below:
    /// drift (per-second), near miss (instant, anti-farm cooldown),
    /// airtime (instant grant via <see cref="GrantInstantRefill"/>, sized
    /// by AirbornePolicy), clean racing (per-second streak), and
    /// drafting/slipstream (per-second plus a small drag-reduction
    /// acceleration hook), on top of the profile's slow base refill so
    /// the tank is never permanently dead.
    /// </summary>
    public static class NitroBoostPolicy
    {
        // ---- Activation / tank ---------------------------------------
        public const float MinimumActivationEnergy = 0.12f;
        public const float MinimumActivationSpeedMetersPerSecond = 6f;
        public const float CooldownSeconds = 0.8f;
        public const float BoostRampInPerSecond = 4.5f;
        public const float BoostRampOutPerSecond = 3f;

        // ---- Force curve ----------------------------------------------
        /// <summary>Force is softer off the line, full once rolling.</summary>
        public const float LowSpeedForceScale = 0.65f;
        public const float FullForceSpeedRatio = 0.45f;
        /// <summary>
        /// Force eases off from this fraction of the boosted top speed so
        /// the car settles onto the higher ceiling instead of slamming
        /// the speed clamp at full shove.
        /// </summary>
        public const float TopSpeedForceTaperStartRatio = 0.88f;
        /// <summary>Force fraction remaining at the boosted top speed.</summary>
        public const float TopSpeedForceTaperFloor = 0.15f;

        // ---- Presentation hooks (values only) --------------------------
        public const float MaxFovDeltaDegrees = 9f;
        public const float MaxShakeAmplitude = 0.35f;
        /// <summary>Pitch multiplier rise at full blend (1 → 1.18).</summary>
        public const float MaxAudioPitchRise = 0.18f;
        /// <summary>
        /// Light streaks lag the flame: they only appear once blend passes
        /// this, then ramp to full, so short taps don't strobe the post FX.
        /// </summary>
        public const float LightStreakBlendThreshold = 0.35f;

        // ---- Meter income (energy/second unless noted) -----------------
        /// <summary>Hard cap on summed bonus income, any source mix.</summary>
        public const float MaxBonusRefillPerSecond = 0.14f;
        public const float DriftRefillPerScoreRate = 0.00015f;
        public const float MaxDriftRefillPerSecond = 0.10f;
        /// <summary>Instant near-miss grant at closeness 0 / 1.</summary>
        public const float NearMissRefillMin = 0.02f;
        public const float NearMissRefillMax = 0.07f;
        public const float NearMissMinimumCloseness = 0.05f;
        public const float NearMissMinimumSpeedMetersPerSecond = 12f;
        public const float NearMissCooldownSeconds = 1.2f;
        /// <summary>Clean streak must last this long before it pays.</summary>
        public const float CleanStreakMinimumSeconds = 2f;
        /// <summary>Clean streak length at which income reaches its cap.</summary>
        public const float CleanStreakFullSeconds = 8f;
        public const float CleanMinimumSpeedRatio = 0.35f;
        public const float MaxCleanRefillPerSecond = 0.03f;
        /// <summary>Slipstream window behind the car ahead, metres of gap.</summary>
        public const float DraftingMinimumGapMeters = 2.5f;
        public const float DraftingPeakGapMeters = 8f;
        public const float DraftingMaximumGapMeters = 28f;
        /// <summary>Lateral offset from the wake centre that kills drafting.</summary>
        public const float DraftingMaximumLateralOffsetMeters = 2.2f;
        public const float DraftingMinimumSpeedRatio = 0.30f;
        public const float MaxDraftingRefillPerSecond = 0.055f;
        /// <summary>
        /// Drag-reduction acceleration at full slipstream, m/s². A hook
        /// value: the longitudinal owner adds it along car forward.
        /// </summary>
        public const float MaxSlipstreamAccelerationMetersPerSecondSquared = 2.2f;

        /// <param name="refillBonusPerSecond">
        /// Extra energy/second earned this step (drift, clean racing,
        /// drafting — see <see cref="BonusRefillPerSecond"/>). Sanitised
        /// and capped here; ignored while boosting or in cooldown.
        /// </param>
        /// <param name="grounded">Nitro does not fire mid-air.</param>
        /// <param name="forwardSpeedMetersPerSecond">
        /// Signed, car-local. Activation needs real forward speed:
        /// reversing fast must not fire a forward boost.
        /// </param>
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
            state.NearMissCooldownRemainingSeconds =
                Math.Max(FiniteOr(state.NearMissCooldownRemainingSeconds, 0f), 0f);
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
                return Result(state, profile, forwardSpeedMetersPerSecond, false, false);

            var justStarted = false;
            var justEnded = false;

            state.NearMissCooldownRemainingSeconds = Math.Max(
                state.NearMissCooldownRemainingSeconds - deltaTime, 0f);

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
                && forwardSpeedMetersPerSecond >= MinimumActivationSpeedMetersPerSecond)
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
                var bonus = HandlingMath.Clamp(
                    FiniteOr(refillBonusPerSecond, 0f), 0f, MaxBonusRefillPerSecond);
                var refill = profile.NitroRefillPerSecond + bonus;
                state.Energy = HandlingMath.Clamp01(state.Energy + (refill * deltaTime));
            }

            var blendTarget = state.Phase == NitroPhase.Active ? 1f : 0f;
            var blendRate = blendTarget > state.BoostBlend
                ? BoostRampInPerSecond
                : BoostRampOutPerSecond;
            state.BoostBlend = HandlingMath.MoveTowards(
                HandlingMath.Clamp01(state.BoostBlend), blendTarget, blendRate * deltaTime);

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
                : Math.Abs(FiniteOr(forwardSpeedMetersPerSecond, 0f))
                  / profile.MaxSpeedMetersPerSecond;
            // Smoothstepped like the legacy VehicleSpiritPolicy curve so
            // both drive paths punch with the same shape.
            var forceScale = HandlingMath.Lerp(
                LowSpeedForceScale,
                1f,
                HandlingMath.SmoothStep01(
                    HandlingMath.InverseLerp(0f, FullForceSpeedRatio, speedRatio)));
            var boostedTopRatio = Math.Max(profile.NitroTopSpeedMultiplier, 1f);
            var taper = HandlingMath.Lerp(
                1f,
                TopSpeedForceTaperFloor,
                HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                    TopSpeedForceTaperStartRatio * boostedTopRatio,
                    boostedTopRatio,
                    speedRatio)));
            var force = state.Phase == NitroPhase.Active
                ? profile.NitroForceMetersPerSecondSquared * forceScale * taper * blend
                : 0f;
            var streak = HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                LightStreakBlendThreshold, 1f, blend));
            return new NitroStepResult(
                state,
                force,
                HandlingMath.Lerp(1f, profile.NitroTopSpeedMultiplier, blend),
                MaxFovDeltaDegrees * blend,
                MaxShakeAmplitude * blend,
                blend,
                blend,
                1f + (MaxAudioPitchRise * blend),
                streak,
                justStarted,
                justEnded);
        }

        // ---- Meter income sources --------------------------------------

        /// <summary>
        /// Summed, capped bonus income for one step. The single entry
        /// point callers should use; <see cref="Step"/> re-caps as a
        /// backstop for callers passing a raw bonus.
        /// </summary>
        public static float BonusRefillPerSecond(NitroMeterSources sources)
        {
            var total = DriftRefillPerSecond(sources.DriftScoreRatePerSecond)
                        + HandlingMath.Clamp(
                            FiniteOr(sources.CleanRefillPerSecond, 0f),
                            0f, MaxCleanRefillPerSecond)
                        + DraftingRefillPerSecond(sources.DraftingStrength01);
            return HandlingMath.Clamp(total, 0f, MaxBonusRefillPerSecond);
        }

        /// <summary>Refill earned by a drift step, energy/second.</summary>
        public static float DriftRefillPerSecond(float driftScoreRatePerSecond)
        {
            // A strong sustained drift (score rate ~600) refills about
            // 0.09/s on top of base refill: roughly 4s of drifting earns
            // 1.5s of boost. Capped so one endless slide can't farm forever.
            return HandlingMath.Clamp(
                FiniteOr(driftScoreRatePerSecond, 0f) * DriftRefillPerScoreRate,
                0f, MaxDriftRefillPerSecond);
        }

        /// <summary>Instant refill for a near miss / clean overtake, 0..1 energy.</summary>
        public static float NearMissRefill(float closeness01)
        {
            return HandlingMath.Lerp(
                NearMissRefillMin, NearMissRefillMax, HandlingMath.Clamp01(closeness01));
        }

        /// <summary>
        /// Grant a near miss into the tank, with the gates the raw
        /// <see cref="NearMissRefill"/> curve cannot express: real forward
        /// speed, a genuinely close pass, and an anti-farm cooldown so
        /// weaving past one car cannot print boost. Allowed while Active
        /// (a close pass mid-boost extends it, NFS-style); refused in
        /// Cooldown. Returns the updated state; check
        /// <paramref name="grantedEnergy"/> for whether it paid.
        /// </summary>
        public static NitroState GrantNearMiss(
            NitroState state,
            float closeness01,
            float forwardSpeedMetersPerSecond,
            out float grantedEnergy)
        {
            grantedEnergy = 0f;
            state.Energy = HandlingMath.Clamp01(state.Energy);
            if (state.Phase == NitroPhase.Cooldown
                || state.NearMissCooldownRemainingSeconds > 0f
                || !(closeness01 > NearMissMinimumCloseness)
                || forwardSpeedMetersPerSecond < NearMissMinimumSpeedMetersPerSecond)
            {
                return state;
            }

            var before = state.Energy;
            state.Energy = HandlingMath.Clamp01(state.Energy + NearMissRefill(closeness01));
            grantedEnergy = state.Energy - before;
            state.NearMissCooldownRemainingSeconds = NearMissCooldownSeconds;
            return state;
        }

        /// <summary>
        /// Grant an instant refill sized elsewhere (airtime landing,
        /// drift-exit bonus) into a Ready tank. Refused while Active or
        /// in Cooldown so instant grants cannot extend a boost or skip
        /// the lockout; near misses are the one deliberate exception
        /// (<see cref="GrantNearMiss"/>).
        /// </summary>
        public static NitroState GrantInstantRefill(
            NitroState state, float energyAmount, out float grantedEnergy)
        {
            grantedEnergy = 0f;
            state.Energy = HandlingMath.Clamp01(state.Energy);
            if (state.Phase != NitroPhase.Ready || !(energyAmount > 0f))
                return state;

            var before = state.Energy;
            state.Energy = HandlingMath.Clamp01(state.Energy + energyAmount);
            grantedEnergy = state.Energy - before;
            return state;
        }

        /// <summary>
        /// Clean-racing income: grounded, carrying real speed, and no
        /// contact for a sustained streak. Ramps from
        /// <see cref="CleanStreakMinimumSeconds"/> to the cap at
        /// <see cref="CleanStreakFullSeconds"/>, scaled by speed so
        /// cruising slowly in a straight line earns almost nothing.
        /// </summary>
        public static float CleanRacingRefillPerSecond(
            float forwardSpeedMetersPerSecond,
            float maxSpeedMetersPerSecond,
            float secondsSinceContact,
            bool grounded)
        {
            if (!grounded || maxSpeedMetersPerSecond <= 0f)
                return 0f;
            var speedRatio = FiniteOr(forwardSpeedMetersPerSecond, 0f)
                             / maxSpeedMetersPerSecond;
            if (speedRatio < CleanMinimumSpeedRatio
                || !(secondsSinceContact >= CleanStreakMinimumSeconds))
            {
                return 0f;
            }

            var streak = HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                CleanStreakMinimumSeconds, CleanStreakFullSeconds, secondsSinceContact));
            var speedScale = HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                CleanMinimumSpeedRatio, 1f, speedRatio));
            return MaxCleanRefillPerSecond * streak * speedScale;
        }

        /// <summary>
        /// Slipstream strength 0..1 behind the car ahead. The caller
        /// measures gap/lateral offset to the nearest opponent ahead;
        /// this owns the window shape: nothing point-blank (that is a
        /// near miss / collision, not a draft), peak in the pocket,
        /// fading with gap, lateral offset and low speed.
        /// </summary>
        public static float DraftingStrength(
            float gapMeters,
            float lateralOffsetMeters,
            float forwardSpeedMetersPerSecond,
            float maxSpeedMetersPerSecond)
        {
            if (maxSpeedMetersPerSecond <= 0f
                || !(gapMeters >= DraftingMinimumGapMeters)
                || gapMeters > DraftingMaximumGapMeters)
            {
                return 0f;
            }

            var speedRatio = FiniteOr(forwardSpeedMetersPerSecond, 0f)
                             / maxSpeedMetersPerSecond;
            if (speedRatio < DraftingMinimumSpeedRatio)
                return 0f;

            var gapScale = gapMeters <= DraftingPeakGapMeters
                ? HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                    DraftingMinimumGapMeters, DraftingPeakGapMeters, gapMeters))
                : 1f - HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                    DraftingPeakGapMeters, DraftingMaximumGapMeters, gapMeters));
            var lateralScale = 1f - HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                0f, DraftingMaximumLateralOffsetMeters,
                Math.Abs(FiniteOr(lateralOffsetMeters, float.MaxValue))));
            var speedScale = HandlingMath.SmoothStep01(HandlingMath.InverseLerp(
                DraftingMinimumSpeedRatio, 1f, speedRatio));
            return HandlingMath.Clamp01(gapScale * lateralScale * speedScale);
        }

        /// <summary>Drafting meter income at a slipstream strength, energy/second.</summary>
        public static float DraftingRefillPerSecond(float draftingStrength01)
        {
            return MaxDraftingRefillPerSecond * HandlingMath.Clamp01(draftingStrength01);
        }

        /// <summary>
        /// Slipstream drag-reduction acceleration hook, m/s² along car
        /// forward. Zero outside the wake; the longitudinal owner decides
        /// stacking with throttle/nitro.
        /// </summary>
        public static float SlipstreamAccelerationMetersPerSecondSquared(
            float draftingStrength01)
        {
            return MaxSlipstreamAccelerationMetersPerSecondSquared
                   * HandlingMath.Clamp01(draftingStrength01);
        }

        private static float FiniteOr(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }
    }
}
