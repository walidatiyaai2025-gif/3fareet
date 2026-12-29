using System;
using Afareet.Vehicle.Handling;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Legacy (non-handling-authority) nitro/drift-energy policy. Meter
    /// income curves delegate to <see cref="NitroBoostPolicy"/> so the
    /// legacy and authority paths earn boost from the same sources at
    /// the same rates (NFS §3: drift, near miss, airtime, clean racing,
    /// drafting/slipstream) instead of drifting apart.
    /// </summary>
    public static class VehicleSpiritPolicy
    {
        public static float NitroForceScale(float speedMetersPerSecond, float maxSpeedMetersPerSecond, float lowSpeedScale, float fullForceSpeedRatio)
        {
            if (maxSpeedMetersPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(maxSpeedMetersPerSecond));

            var speed01 = Mathf.Clamp01(Mathf.Abs(speedMetersPerSecond) / maxSpeedMetersPerSecond);
            var minimumScale = Mathf.Clamp(lowSpeedScale, 0f, 1f);
            var fullAt = Mathf.Clamp(fullForceSpeedRatio, 0.05f, 1f);
            var t = Mathf.Clamp01(speed01 / fullAt);
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(minimumScale, 1f, t);
        }

        public static float AdvanceCooldown(float currentSeconds, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));

            return Mathf.Max(0f, currentSeconds - deltaTime);
        }

        public static bool CanActivateNitro(bool requested, float energy, float cooldownRemaining, float speedKph, float minimumEnergy, float minimumSpeedKph)
        {
            return requested
                && cooldownRemaining <= 0f
                && energy >= Mathf.Clamp01(minimumEnergy)
                && speedKph >= Mathf.Max(0f, minimumSpeedKph);
        }

        /// <summary>
        /// Grounded, signed-forward-speed activation gate matching the
        /// authority path: nitro never fires mid-air or while reversing
        /// fast (callers previously passed |speed| and gated grounded
        /// themselves, so the two paths could disagree).
        /// </summary>
        public static bool CanActivateNitro(bool requested, bool grounded, float energy, float cooldownRemaining, float forwardSpeedKph, float minimumEnergy, float minimumSpeedKph)
        {
            return grounded
                && CanActivateNitro(
                    requested, energy, cooldownRemaining,
                    forwardSpeedKph, minimumEnergy, minimumSpeedKph);
        }

        public static float StepNitroEnergy(float currentEnergy, bool active, bool canRecharge, float deltaTime, float consumptionPerSecond, float rechargePerSecond)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (consumptionPerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(consumptionPerSecond));
            if (rechargePerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(rechargePerSecond));

            var energy = Mathf.Clamp01(currentEnergy);
            if (active)
                energy -= consumptionPerSecond * deltaTime;
            else if (canRecharge)
                energy += rechargePerSecond * deltaTime;

            return Mathf.Clamp01(energy);
        }

        /// <summary>
        /// <see cref="StepNitroEnergy"/> plus earned bonus income
        /// (drift/clean/drafting via
        /// <see cref="NitroBoostPolicy.BonusRefillPerSecond"/>). Bonus
        /// only pays while recharging — never while boosting or in
        /// cooldown — and is re-capped here so a raw caller value cannot
        /// out-farm the authority path.
        /// </summary>
        public static float StepNitroEnergyWithBonus(float currentEnergy, bool active, bool canRecharge, float deltaTime, float consumptionPerSecond, float rechargePerSecond, float bonusRefillPerSecond)
        {
            if (float.IsNaN(bonusRefillPerSecond) || float.IsInfinity(bonusRefillPerSecond))
                throw new ArgumentOutOfRangeException(nameof(bonusRefillPerSecond));

            var bonus = canRecharge && !active
                ? Mathf.Clamp(bonusRefillPerSecond, 0f, NitroBoostPolicy.MaxBonusRefillPerSecond)
                : 0f;
            return StepNitroEnergy(
                currentEnergy, active, canRecharge, deltaTime,
                consumptionPerSecond, rechargePerSecond + bonus);
        }

        /// <summary>Instant near-miss grant size, 0..1 energy. Gate with a cooldown at the caller, or use the authority path's GrantNearMiss.</summary>
        public static float NearMissRefill(float closeness01)
        {
            return NitroBoostPolicy.NearMissRefill(closeness01);
        }

        /// <summary>Clean-racing income, energy/second. See NitroBoostPolicy for the streak/speed shape.</summary>
        public static float CleanRacingRefillPerSecond(float forwardSpeedMetersPerSecond, float maxSpeedMetersPerSecond, float secondsSinceContact, bool grounded)
        {
            return NitroBoostPolicy.CleanRacingRefillPerSecond(
                forwardSpeedMetersPerSecond, maxSpeedMetersPerSecond,
                secondsSinceContact, grounded);
        }

        /// <summary>Slipstream strength 0..1 behind the car ahead. See NitroBoostPolicy for the wake window.</summary>
        public static float DraftingStrength(float gapMeters, float lateralOffsetMeters, float forwardSpeedMetersPerSecond, float maxSpeedMetersPerSecond)
        {
            return NitroBoostPolicy.DraftingStrength(
                gapMeters, lateralOffsetMeters,
                forwardSpeedMetersPerSecond, maxSpeedMetersPerSecond);
        }

        /// <summary>Drafting meter income at a slipstream strength, energy/second.</summary>
        public static float DraftingRefillPerSecond(float draftingStrength01)
        {
            return NitroBoostPolicy.DraftingRefillPerSecond(draftingStrength01);
        }

        /// <summary>Slipstream drag-reduction acceleration hook, m/s² along car forward.</summary>
        public static float SlipstreamAccelerationMetersPerSecondSquared(float draftingStrength01)
        {
            return NitroBoostPolicy.SlipstreamAccelerationMetersPerSecondSquared(draftingStrength01);
        }

        public static bool CanChargeDrift(bool driftRequested, float steerInput, float speedKph, float lateralSlipMetersPerSecond, float minimumSteer, float minimumSpeedKph, float minimumSlipMetersPerSecond)
        {
            return driftRequested
                && Mathf.Abs(steerInput) >= Mathf.Clamp01(minimumSteer)
                && Mathf.Abs(speedKph) >= Mathf.Max(0f, minimumSpeedKph)
                && Mathf.Abs(lateralSlipMetersPerSecond) >= Mathf.Max(0f, minimumSlipMetersPerSecond);
        }

        public static float StepDriftEnergy(
            float currentEnergy,
            bool driftRequested,
            float steerInput,
            float speedKph,
            float lateralSlipMetersPerSecond,
            float deltaTime,
            float gainPerSecond,
            float decayPerSecond,
            float minimumSteer,
            float minimumSpeedKph,
            float minimumSlipMetersPerSecond,
            float fullGainSlipMetersPerSecond)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (gainPerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(gainPerSecond));
            if (decayPerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(decayPerSecond));

            var energy = Mathf.Clamp01(currentEnergy);
            var canCharge = CanChargeDrift(
                driftRequested,
                steerInput,
                speedKph,
                lateralSlipMetersPerSecond,
                minimumSteer,
                minimumSpeedKph,
                minimumSlipMetersPerSecond);

            if (!canCharge)
                return Mathf.Clamp01(energy - decayPerSecond * deltaTime);

            var minimumSlip = Mathf.Max(0f, minimumSlipMetersPerSecond);
            var fullSlip = Mathf.Max(minimumSlip + 0.01f, fullGainSlipMetersPerSecond);
            var slip01 = Mathf.InverseLerp(minimumSlip, fullSlip, Mathf.Abs(lateralSlipMetersPerSecond));
            var gainScale = Mathf.Lerp(0.25f, 1f, slip01);
            return Mathf.Clamp01(energy + gainPerSecond * gainScale * deltaTime);
        }
    }
}
