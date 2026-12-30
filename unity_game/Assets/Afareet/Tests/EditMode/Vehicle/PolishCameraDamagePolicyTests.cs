using Afareet.Vehicle.Polish;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Vehicle
{
    public sealed class PolishCameraDamagePolicyTests
    {
        [Test]
        public void FovKickOnlyAtTopSpeedAndNeverPastCeiling()
        {
            Assert.AreEqual(0f, PolishCameraPolicy.SpeedFovKick(
                60f, 150f, false, 62f, false), 0.001f);
            Assert.Greater(PolishCameraPolicy.SpeedFovKick(
                165f, 150f, true, 70f, false), 2f);
            var kick = PolishCameraPolicy.SpeedFovKick(
                220f, 150f, true, 85f, false);
            Assert.LessOrEqual(85f + kick,
                PolishCameraPolicy.FovCeilingDegrees + 0.001f);
            Assert.AreEqual(0f, PolishCameraPolicy.SpeedFovKick(
                220f, 150f, true, 62f, reducedMotion: true), 0.001f);
            Assert.AreEqual(0f, PolishCameraPolicy.SpeedFovKick(
                float.NaN, 150f, false, 62f, false), 0.001f);
        }

        [Test]
        public void DriftOffsetDeadZonedClampedAndSigned()
        {
            Assert.AreEqual(0f, PolishCameraPolicy.DriftYawOffsetDegrees(
                3f, true, false), 0.001f);
            Assert.Greater(PolishCameraPolicy.DriftYawOffsetDegrees(
                25f, true, false), 3f);
            Assert.Less(PolishCameraPolicy.DriftYawOffsetDegrees(
                -25f, true, false), -3f);
            Assert.LessOrEqual(Mathf.Abs(
                PolishCameraPolicy.DriftYawOffsetDegrees(90f, true, false)),
                PolishCameraPolicy.MaxDriftYawDegrees);
            // Lateral shift opposes the slide.
            Assert.Less(PolishCameraPolicy.DriftLateralMeters(
                25f, true, false), 0f);
            Assert.AreEqual(0f, PolishCameraPolicy.DriftYawOffsetDegrees(
                25f, true, reducedMotion: true), 0.001f);
        }

        [Test]
        public void SlipAngleSignAndGuards()
        {
            var right = PolishCameraPolicy.SlipAngleDegrees(
                Vector3.forward, new Vector3(5f, 0f, 10f));
            Assert.Greater(right, 10f);
            var left = PolishCameraPolicy.SlipAngleDegrees(
                Vector3.forward, new Vector3(-5f, 0f, 10f));
            Assert.Less(left, -10f);
            Assert.AreEqual(0f, PolishCameraPolicy.SlipAngleDegrees(
                Vector3.forward, Vector3.zero), 0.001f);
        }

        [Test]
        public void LandingDipNeedsAirAndProfileIsHump()
        {
            Assert.AreEqual(0f, PolishCameraPolicy.LandingDipMeters(
                0.05f, 6f, false), 0.001f);
            Assert.Greater(PolishCameraPolicy.LandingDipMeters(
                0.8f, 7f, false), 0.1f);
            Assert.LessOrEqual(PolishCameraPolicy.LandingDipMeters(
                5f, 30f, false), PolishCameraPolicy.MaxLandingDipMeters);
            Assert.AreEqual(0f, PolishCameraPolicy.LandingDipProfile(0f), 0.001f);
            Assert.AreEqual(0f, PolishCameraPolicy.LandingDipProfile(1f), 0.001f);
            Assert.Greater(PolishCameraPolicy.LandingDipProfile(0.5f), 0.9f);
        }

        [Test]
        public void NearMissAndCrashScaleAndRespectReducedMotion()
        {
            Assert.AreEqual(0f, PolishCameraPolicy.NearMissWhooshMeters(
                2f, 10f, 120f, false), 0.001f); // not closing enough
            Assert.Greater(PolishCameraPolicy.NearMissWhooshMeters(
                1.8f, 60f, 140f, false), 0.08f);
            Assert.AreEqual(0f, PolishCameraPolicy.NearMissWhooshMeters(
                1.8f, 60f, 140f, reducedMotion: true), 0.001f);
            Assert.AreEqual(0f, PolishCameraPolicy.CrashKickMeters(4f, false), 0.001f);
            Assert.Greater(PolishCameraPolicy.CrashKickMeters(20f, false),
                PolishCameraPolicy.CrashKickMeters(9f, false));
            Assert.AreEqual(0f, PolishCameraPolicy.CrashKickMeters(
                20f, reducedMotion: true), 0.001f);
        }

        [Test]
        public void DamageAccumulatesWithDiminishingReturns()
        {
            Assert.AreEqual(0f, VehicleDamagePolicy.DamageForImpact(4f, 0f), 0.001f);
            var clean = VehicleDamagePolicy.Accumulate(0f, 18f);
            Assert.Greater(clean, 0.3f);
            Assert.Less(clean, 0.45f);
            var wrecked = VehicleDamagePolicy.Accumulate(0.95f, 18f);
            Assert.Less(wrecked - 0.95f, 0.03f);
            Assert.LessOrEqual(VehicleDamagePolicy.Accumulate(0.99f, 40f), 1f);
            Assert.AreEqual(0.5f, VehicleDamagePolicy.Accumulate(0.5f, float.NaN), 0.001f);
        }

        [Test]
        public void DamageVisualsAreMonotoneAndThresholded()
        {
            Assert.AreEqual(0f, VehicleDamagePolicy.SmokeRatePerSecond(0.2f), 0.001f);
            Assert.Greater(VehicleDamagePolicy.SmokeRatePerSecond(0.9f),
                VehicleDamagePolicy.SmokeRatePerSecond(0.5f));
            Assert.Greater(VehicleDamagePolicy.SmokeDarkness(0.9f),
                VehicleDamagePolicy.SmokeDarkness(0.5f));
            Assert.AreEqual(1f, VehicleDamagePolicy.PaintDarkening(0f), 0.001f);
            Assert.Less(VehicleDamagePolicy.PaintDarkening(1f), 0.6f);
            Assert.AreEqual(0, VehicleDamagePolicy.ScratchCount(0.05f));
            Assert.AreEqual(VehicleDamagePolicy.MaxScratches,
                VehicleDamagePolicy.ScratchCount(1f));
            Assert.AreEqual(0f, VehicleDamagePolicy.HeadlightFlicker(0.5f), 0.001f);
            Assert.Greater(VehicleDamagePolicy.HeadlightFlicker(1f), 0.4f);
        }

        [Test]
        public void HeadlightPoolByStageAndSpeed()
        {
            Assert.Greater(VehicleDamagePolicy.HeadlightPoolStrength("cairo_night"),
                VehicleDamagePolicy.HeadlightPoolStrength("giza"));
            Assert.Greater(VehicleDamagePolicy.HeadlightPoolStrength("unknown_stage"), 0f);
            Assert.Greater(VehicleDamagePolicy.HeadlightPoolLength(170f),
                VehicleDamagePolicy.HeadlightPoolLength(0f));
        }
    }
}
