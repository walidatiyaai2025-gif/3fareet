using System;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>Q2-HANDLING-001: weight transfer, suspension, grip breakaway.</summary>
    public sealed class Q2WeightGripContractTests
    {
        [Test]
        public void CombinedBrakeAndCorner_CornersNeverNegative_MarginalsExact()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Muscle);
            foreach (var longitudinal in new[] { -80f, -25f, 0f, 25f, 80f })
            foreach (var lateral in new[] { -80f, -20f, 0f, 20f, 80f })
            {
                var loads = WeightTransferPolicy.ComputeLoads(profile, longitudinal, lateral);
                var fl = loads.CornerShare(true, true);
                var fr = loads.CornerShare(true, false);
                var rl = loads.CornerShare(false, true);
                var rr = loads.CornerShare(false, false);
                Assert.That(fl, Is.GreaterThanOrEqualTo(0f));
                Assert.That(fr, Is.GreaterThanOrEqualTo(0f));
                Assert.That(rl, Is.GreaterThanOrEqualTo(0f));
                Assert.That(rr, Is.GreaterThanOrEqualTo(0f));
                Assert.That(fl + fr + rl + rr, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(fl + fr, Is.EqualTo(loads.FrontAxleShare).Within(0.0001f));
                Assert.That(fl + rl, Is.EqualTo(loads.LeftShare).Within(0.0001f));
            }
        }

        [Test]
        public void NonFiniteAcceleration_ReadsAsNoTransfer_NotPinnedAxle()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var loads = WeightTransferPolicy.ComputeLoads(profile, float.NaN, float.PositiveInfinity);
            Assert.That(loads.FrontAxleShare,
                Is.EqualTo(profile.StaticFrontLoadShare).Within(0.0001f));
            Assert.That(loads.LeftShare, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(loads.PitchDegrees, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(loads.RollDegrees, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void PitchRoll_SoftSaturate_MonotonicAndInsideCaps()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Sport);
            var previousPitch = -1f;
            foreach (var brake in new[] { 0f, 5f, 10f, 20f, 40f, 200f })
            {
                var loads = WeightTransferPolicy.ComputeLoads(profile, -brake, brake);
                Assert.That(loads.PitchDegrees, Is.GreaterThan(previousPitch));
                Assert.That(loads.PitchDegrees,
                    Is.LessThan(WeightTransferPolicy.MaxPitchDegrees));
                Assert.That(loads.RollDegrees,
                    Is.LessThan(WeightTransferPolicy.MaxRollDegrees));
                previousPitch = loads.PitchDegrees;
            }
        }

        [Test]
        public void TireGripCurve_PeaksThenFallsGraduallyToResidualFloor()
        {
            // Caller data: peak 8 deg, residual 0.72 reached at 28 deg.
            Assert.That(HandlingMath.TireGripCurveScale(0f, 8f, 28f, 0.72f),
                Is.EqualTo(0f).Within(0.0001f));
            Assert.That(HandlingMath.TireGripCurveScale(8f, 8f, 28f, 0.72f),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(HandlingMath.TireGripCurveScale(-8f, 8f, 28f, 0.72f),
                Is.EqualTo(1f).Within(0.0001f));
            var justPastPeak = HandlingMath.TireGripCurveScale(10f, 8f, 28f, 0.72f);
            var midFall = HandlingMath.TireGripCurveScale(18f, 8f, 28f, 0.72f);
            var atResidual = HandlingMath.TireGripCurveScale(28f, 8f, 28f, 0.72f);
            var wayPast = HandlingMath.TireGripCurveScale(90f, 8f, 28f, 0.72f);
            // Predictable breakaway: no cliff just past the peak, monotonic
            // fall, then a held residual floor (never zero grip).
            Assert.That(justPastPeak, Is.GreaterThan(0.95f));
            Assert.That(midFall, Is.LessThan(justPastPeak));
            Assert.That(midFall, Is.GreaterThan(atResidual));
            Assert.That(atResidual, Is.EqualTo(0.72f).Within(0.0001f));
            Assert.That(wayPast, Is.EqualTo(0.72f).Within(0.0001f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => HandlingMath.TireGripCurveScale(5f, 8f, 8f, 0.7f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => HandlingMath.TireGripCurveScale(5f, 8f, 28f, float.NaN));
        }

        [Test]
        public void CombinedSlip_InsideCircleUnscaled_OutsideScaledOntoCircle()
        {
            Assert.That(HandlingMath.CombinedSlipScale(0.6f, 0.8f),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(HandlingMath.CombinedSlipScale(0f, 0f),
                Is.EqualTo(1f).Within(0.0001f));
            // Braking at the limit while cornering at the limit: both axes
            // share the circle instead of either keeping full grip.
            var scale = HandlingMath.CombinedSlipScale(1f, 1f);
            Assert.That(scale, Is.EqualTo(0.7071f).Within(0.001f));
            Assert.That(HandlingMath.CombinedSlipScale(float.NaN, 0.5f),
                Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void SpinSeverity_ZeroUntilGrossOverInputOnBothSignals()
        {
            float Severity(float utilization, float slip) =>
                HandlingMath.GrossOverInputSpinSeverity01(
                    utilization, slip, 1.15f, 1.6f, 45f, 75f);
            Assert.That(Severity(1f, 30f), Is.EqualTo(0f));       // at the limit
            Assert.That(Severity(0.9f, 70f), Is.EqualTo(0f));     // held drift
            Assert.That(Severity(1.5f, 20f), Is.EqualTo(0f));     // demand only
            Assert.That(Severity(1.15f, 45f), Is.EqualTo(0f));    // thresholds
            Assert.That(Severity(1.6f, 75f), Is.EqualTo(1f).Within(0.0001f));
            var mid = Severity(1.375f, 60f);
            Assert.That(mid, Is.GreaterThan(0f));
            Assert.That(mid, Is.LessThan(1f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                HandlingMath.GrossOverInputSpinSeverity01(1f, 10f, 0.9f, 1.6f, 45f, 75f));
        }

        [Test]
        public void SuspensionForce_CompressionReboundBumpStopAndFloor()
        {
            var coefficients = WheelSuspensionMath.Calculate(1200f, 4, 2.2f, 0.7f);
            var settings = new WheelSuspensionTravelSettings(0.18f, 1.6f, 0.7f, 3f);

            var atRest = WheelSuspensionMath.SuspensionForceNewtons(
                0.05f, 0f, coefficients, settings);
            Assert.That(atRest,
                Is.EqualTo(coefficients.SpringRate * 0.05f).Within(0.01f));

            // Same |velocity|: rebound (extending) is damped harder, so it
            // unloads the corner more than compression loads it.
            var compressing = WheelSuspensionMath.SuspensionForceNewtons(
                0.05f, 0.5f, coefficients, settings);
            var rebounding = WheelSuspensionMath.SuspensionForceNewtons(
                0.05f, -0.5f, coefficients, settings);
            Assert.That(compressing - atRest, Is.GreaterThan(0f));
            Assert.That(atRest - rebounding,
                Is.GreaterThan(compressing - atRest));

            // Bump stop: force per extra travel firms up progressively and
            // travel past the limit clamps instead of exploding.
            var beforeBump = WheelSuspensionMath.SuspensionForceNewtons(
                0.12f, 0f, coefficients, settings);
            var fullTravel = WheelSuspensionMath.SuspensionForceNewtons(
                0.18f, 0f, coefficients, settings);
            var beyondTravel = WheelSuspensionMath.SuspensionForceNewtons(
                5f, 0f, coefficients, settings);
            Assert.That(fullTravel - beforeBump,
                Is.GreaterThan(coefficients.SpringRate * 0.06f));
            Assert.That(beyondTravel, Is.EqualTo(fullTravel).Within(0.01f));

            // Fast rebound at droop can never pull the tyre into the road,
            // and a NaN sample reads as unloaded, not NaN force.
            Assert.That(WheelSuspensionMath.SuspensionForceNewtons(
                0f, -10f, coefficients, settings), Is.EqualTo(0f));
            Assert.That(WheelSuspensionMath.SuspensionForceNewtons(
                float.NaN, float.NaN, coefficients, settings), Is.EqualTo(0f));
        }

        [Test]
        public void Suspension_StaticSagAndFiniteGuards()
        {
            var coefficients = WheelSuspensionMath.Calculate(1200f, 4, 2.2f, 0.7f);
            var sag = WheelSuspensionMath.StaticCompressionMeters(
                300f, coefficients.SpringRate);
            Assert.That(sag, Is.GreaterThan(0.01f));
            Assert.That(sag, Is.LessThan(0.18f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => WheelSuspensionMath.Calculate(float.NaN, 4, 2.2f, 0.7f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new WheelSuspensionTravelSettings(0.18f, 1.6f, 1f, 3f));
        }

        [Test]
        public void BodySmoothing_ReboundSlowerThanCompression_NaNSafe()
        {
            // Loading toward 5 deg at compression rate vs recovering to 0
            // at rebound rate over the same step: recovery moves less.
            var loaded = VehicleGroundingPresentationPolicy.SmoothAsymmetric(
                0f, 5f, 10f, 3f, 0.1f);
            var recovered = VehicleGroundingPresentationPolicy.SmoothAsymmetric(
                5f, 0f, 10f, 3f, 0.1f);
            Assert.That(loaded, Is.GreaterThan(5f - recovered));
            Assert.That(recovered, Is.GreaterThan(0f));
            Assert.That(VehicleGroundingPresentationPolicy.SmoothAsymmetric(
                float.NaN, 5f, 10f, 3f, 0.1f), Is.EqualTo(loaded).Within(0.0001f));
            Assert.That(VehicleGroundingPresentationPolicy.BodyRollDegrees(
                float.NaN, 0.22f, 4.5f, true), Is.EqualTo(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.SmoothAsymmetric(
                    0f, 5f, float.NaN, 3f, 0.1f));
        }
    }
}
