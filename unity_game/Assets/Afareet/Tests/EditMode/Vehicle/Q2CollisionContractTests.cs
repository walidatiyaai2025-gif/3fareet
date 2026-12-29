using System;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Vehicle
{
    /// <summary>Q2-HANDLING-001 collision/recovery contracts (NFS §3):
    /// scrape 5-10% + sparks, head-on bounce never stop, car-car shove,
    /// traffic forgiving, stuck/flip auto-recovery, wrong-way hook.</summary>
    public sealed class Q2CollisionContractTests
    {
        [Test]
        public void WallScrape_LosesOnlyFiveToTenPercent_AcrossScrapeAngles()
        {
            // Angles 3..22 degrees into a wall (normal -Z) at 40 m/s.
            foreach (var degrees in new[] { 3f, 10f, 16f, 22f })
            {
                var radians = degrees * Mathf.Deg2Rad;
                var result = CollisionSlidePolicy.ResolveImpact(
                    40f * Mathf.Cos(radians), 40f * Mathf.Sin(radians),
                    0f, -1f, 1f, 0f);
                Assert.That(result.Applied, Is.True, $"angle {degrees}");
                Assert.That(result.Speed, Is.InRange(40f * 0.90f, 40f * 0.95f),
                    $"scrape at {degrees} deg must lose 5-10%, kept {result.Speed}");
            }
        }

        [Test]
        public void WallScrape_ClassificationSparksAndRetentionInBand()
        {
            var graze = ImpactClassificationPolicy.Classify(40f, 2f, 0f, -1f);
            Assert.That(graze.Kind, Is.EqualTo(ImpactKind.Scrape));
            Assert.That(graze.ShouldEmitSparks, Is.True);
            Assert.That(graze.SpeedRetention, Is.InRange(0.90f, 0.95f));
        }

        [Test]
        public void SustainedScrape_BleedIsTimeBasedNotStepRate()
        {
            var oneSecond = CollisionSlidePolicy.ResolveScrape(30f, 3f, 0f, -1f, 1f);
            Assert.That(oneSecond.VelocityX,
                Is.EqualTo(30f * CollisionSlidePolicy.ScrapeRetentionPerSecond)
                    .Within(0.01f));
            var halfSecond = CollisionSlidePolicy.ResolveScrape(30f, 3f, 0f, -1f, 0.5f);
            Assert.That(halfSecond.VelocityX, Is.GreaterThan(oneSecond.VelocityX));
        }

        [Test]
        public void HeadOn_BouncesBackIntoRoad_NeverStops()
        {
            var result = CollisionSlidePolicy.ResolveImpact(0f, 30f, 0f, -1f, 0f, 1f);
            Assert.That(result.Speed,
                Is.GreaterThanOrEqualTo(30f * CollisionSlidePolicy.MinimumRetainedSpeedRatio));
            // Separating from the wall (normal is -Z), not into it.
            Assert.That(result.VelocityZ, Is.LessThan(0f));
            var classified = ImpactClassificationPolicy.Classify(0f, 60f, 0f, -1f);
            Assert.That(classified.SpeedRetention, Is.GreaterThanOrEqualTo(0.38f));
        }

        [Test]
        public void RivalRearEnd_ShovesOtherForward_KeepsMostSpeed_Separates()
        {
            // Self 30 m/s into rival ahead doing 25 m/s; normal -Z.
            var result = CollisionSlidePolicy.ResolveVehicleImpact(
                0f, 30f, 0f, 25f, 0f, -1f, 0f, 1f, forgivingTraffic: false);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.SelfVelocityZ, Is.GreaterThan(24f),
                "rear-end of a moving car must not bounce like a wall");
            Assert.That(result.OtherVelocityZ, Is.GreaterThan(25f), "rival shoved forward");
            Assert.That(result.OtherVelocityZ - 25f,
                Is.LessThanOrEqualTo(CollisionSlidePolicy.RivalMaxShoveDeltaMetersPerSecond));
            Assert.That(result.SelfVelocityZ, Is.LessThan(result.OtherVelocityZ),
                "pair separates after the shove");
        }

        [Test]
        public void RivalSideShove_KeepsTangentialSpeed_CapsOtherDelta()
        {
            // Self moving +X into rival's side; normal -X.
            var result = CollisionSlidePolicy.ResolveVehicleImpact(
                28f, 10f, 0f, 10f, -1f, 0f, 1f, 0f, forgivingTraffic: false);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.SelfVelocityZ, Is.GreaterThanOrEqualTo(9.5f),
                "tangential speed kept through the shove");
            Assert.That(result.SelfSpeed, Is.GreaterThan(10f));
            Assert.That(Math.Abs(result.OtherVelocityX),
                Is.LessThanOrEqualTo(CollisionSlidePolicy.RivalMaxShoveDeltaMetersPerSecond + 0.001f));
        }

        [Test]
        public void VehicleHeadOn_NeverStops_OtherShoveCapped()
        {
            var result = CollisionSlidePolicy.ResolveVehicleImpact(
                0f, 30f, 0f, -20f, 0f, -1f, 0f, 1f, forgivingTraffic: false);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.SelfSpeed,
                Is.GreaterThanOrEqualTo(30f * CollisionSlidePolicy.MinimumRetainedSpeedRatio - 0.001f));
            Assert.That(result.SelfVelocityZ, Is.LessThan(0f), "bounces back");
            Assert.That(result.OtherVelocityZ - (-20f),
                Is.InRange(0f, CollisionSlidePolicy.RivalMaxShoveDeltaMetersPerSecond + 0.001f),
                "other car pushed back, delta capped");
        }

        [Test]
        public void Traffic_IsMoreForgivingThanRivalAndWall()
        {
            var traffic = CollisionSlidePolicy.ResolveVehicleImpact(
                0f, 30f, 0f, 10f, 0f, -1f, 0f, 1f, forgivingTraffic: true);
            var rival = CollisionSlidePolicy.ResolveVehicleImpact(
                0f, 30f, 0f, 10f, 0f, -1f, 0f, 1f, forgivingTraffic: false);
            Assert.That(traffic.SelfVelocityZ, Is.GreaterThan(rival.SelfVelocityZ));
            Assert.That(traffic.OtherVelocityZ, Is.GreaterThan(rival.OtherVelocityZ),
                "traffic yields");

            var classified = ImpactClassificationPolicy.Classify(
                0f, 30f, 0f, -1f, ImpactTargetKind.TrafficVehicle);
            Assert.That(classified.ControlLockSeconds, Is.EqualTo(0f));
            Assert.That(Math.Abs(classified.YawKickDegreesPerSecond),
                Is.LessThanOrEqualTo(18f));
            var rivalClassified = ImpactClassificationPolicy.Classify(
                0f, 30f, 0f, -1f, ImpactTargetKind.RivalVehicle);
            Assert.That(Math.Abs(rivalClassified.YawKickDegreesPerSecond),
                Is.LessThanOrEqualTo(30f), "no instant spin");
        }

        [Test]
        public void FlipTimer_RecoversOnRoofWithoutThrottleOrGround()
        {
            var timer = 0f;
            for (var i = 0; i < 40; i++)
                timer = VehicleRecoveryPolicy.AdvanceFlipTimer(timer, -0.9f, 0f, 0.05f);
            Assert.That(VehicleRecoveryPolicy.ShouldAutoRecoverFromFlip(timer), Is.True);
            // Upright or still sliding fast: no recovery.
            Assert.That(VehicleRecoveryPolicy.AdvanceFlipTimer(1f, 0.9f, 0f, 0.05f),
                Is.EqualTo(0f));
            Assert.That(VehicleRecoveryPolicy.AdvanceFlipTimer(1f, -0.9f, 80f, 0.05f),
                Is.EqualTo(0f));
            Assert.That(VehicleRecoveryPolicy.FlipSecondsBeforeAutoRecovery,
                Is.LessThanOrEqualTo(2f));
            Assert.That(VehicleRecoveryPolicy.StuckSecondsBeforeAutoRecovery,
                Is.LessThanOrEqualTo(2f));
        }

        [Test]
        public void WrongWay_FastAgainstRouteOnly_AfterOneSecond()
        {
            Assert.That(VehicleRecoveryPolicy.IsWrongWay(0f, -20f, 0f, 1f), Is.True);
            Assert.That(VehicleRecoveryPolicy.IsWrongWay(0f, 20f, 0f, 1f), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsWrongWay(0f, -5f, 0f, 1f), Is.False,
                "slow reversing never counts");
            var timer = VehicleRecoveryPolicy.AdvanceWrongWayTimer(0f, true, 0.5f);
            Assert.That(VehicleRecoveryPolicy.ShouldShowWrongWay(timer), Is.False);
            timer = VehicleRecoveryPolicy.AdvanceWrongWayTimer(timer, true, 0.5f);
            Assert.That(VehicleRecoveryPolicy.ShouldShowWrongWay(timer), Is.True);
            Assert.That(VehicleRecoveryPolicy.AdvanceWrongWayTimer(timer, false, 0.5f),
                Is.EqualTo(0f));
        }

        [Test]
        public void SafeRecoveryRotation_IsUpright()
        {
            var tilted = Quaternion.Euler(25f, 90f, 40f);
            var safe = VehicleRecoveryPolicy.SafeRecoveryRotation(tilted);
            Assert.That(Vector3.Dot(safe * Vector3.up, Vector3.up),
                Is.GreaterThan(0.999f));
        }

        [Test]
        public void NonFiniteInputs_NeverProduceNonFiniteVelocity()
        {
            var slide = CollisionSlidePolicy.ResolveImpact(
                float.NaN, 30f, 0f, -1f, 0f, 1f);
            Assert.That(float.IsNaN(slide.VelocityX), Is.False);
            Assert.That(float.IsNaN(slide.VelocityZ), Is.False);
            var vehicle = CollisionSlidePolicy.ResolveVehicleImpact(
                0f, 30f, float.NaN, 0f, 0f, -1f, 0f, 1f, false);
            Assert.That(float.IsNaN(vehicle.OtherVelocityX), Is.False);
            Assert.That(ImpactClassificationPolicy.Classify(float.NaN, 0f, 0f, -1f).Kind,
                Is.EqualTo(ImpactKind.None));
            Assert.That(VehicleRecoveryPolicy.AdvanceStuckTimer(
                float.NaN, true, 0f, 1f, false, 0.1f), Is.EqualTo(0f));
        }
    }
}
