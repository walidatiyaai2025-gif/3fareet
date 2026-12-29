using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle
{
    public sealed class CollisionSlidePolicyTests
    {
        [Test]
        public void HeadOnHit_NeverZeroesSpeed()
        {
            // 30 m/s straight into a wall whose normal faces -Z; car facing +Z.
            var result = CollisionSlidePolicy.ResolveImpact(0f, 30f, 0f, -1f, 0f, 1f);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.Speed, Is.GreaterThanOrEqualTo(30f * CollisionSlidePolicy.MinimumRetainedSpeedRatio - .001f));
            Assert.That(result.Speed, Is.LessThanOrEqualTo(30f));
        }

        [Test]
        public void AngledHit_KeepsMostTangentialSpeed()
        {
            // Velocity mostly along the wall (+X), slightly into it (+Z into normal -Z).
            var result = CollisionSlidePolicy.ResolveImpact(28f, 6f, 0f, -1f, 1f, 0f);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.VelocityX, Is.GreaterThan(28f * .85f));
            Assert.That(result.Speed, Is.GreaterThan(24f));
        }

        [Test]
        public void SlowNudge_IsLeftToPhysics()
        {
            var result = CollisionSlidePolicy.ResolveImpact(0f, 1.5f, 0f, -1f, 0f, 1f);
            Assert.That(result.Applied, Is.False);
            Assert.That(result.VelocityZ, Is.EqualTo(1.5f).Within(.0001f));
        }

        [Test]
        public void MovingAwayFromWall_IsUntouched()
        {
            var result = CollisionSlidePolicy.ResolveImpact(5f, -20f, 0f, -1f, 0f, 1f);
            Assert.That(result.Applied, Is.False);
        }

        [Test]
        public void Scrape_PreservesTangentialSpeed()
        {
            var result = CollisionSlidePolicy.ResolveScrape(25f, 3f, 0f, -1f);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.VelocityX, Is.GreaterThan(24f));
            Assert.That(result.VelocityZ, Is.EqualTo(0f).Within(.0001f));
        }

        [Test]
        public void AccelerationCurve_LaunchStrongerThanTopEnd()
        {
            Assert.That(VehicleHandlingPolicy.AccelerationScale(0f), Is.GreaterThan(1.1f));
            Assert.That(VehicleHandlingPolicy.AccelerationScale(.5f),
                Is.LessThan(VehicleHandlingPolicy.AccelerationScale(0f)));
            Assert.That(VehicleHandlingPolicy.AccelerationScale(1f), Is.LessThan(.5f));
            Assert.That(VehicleHandlingPolicy.AccelerationScale(2f),
                Is.EqualTo(VehicleHandlingPolicy.AccelerationScale(1f)).Within(.0001f));
        }

        [Test]
        public void SmoothSteer_ReachesFullLockQuicklyButNotInstantly()
        {
            var oneStep = VehicleHandlingPolicy.SmoothSteer(0f, .92f, 1f / 50f);
            Assert.That(oneStep, Is.GreaterThan(0f).And.LessThan(.92f));
            var value = 0f;
            for (var i = 0; i < 10; i++)
                value = VehicleHandlingPolicy.SmoothSteer(value, .92f, 1f / 50f);
            Assert.That(value, Is.EqualTo(.92f).Within(.001f));
        }

        [Test]
        public void PlayerCruiseAndSteer_AreNoLongerCappedBelowRivals()
        {
            Assert.That(MobileDriveInputPolicy.TiltCruiseThrottle, Is.GreaterThanOrEqualTo(.9f));
            Assert.That(MobileDriveInputPolicy.TouchSteerMagnitude, Is.GreaterThanOrEqualTo(.9f));
            // Cruise throttle must count as drive intent for stuck recovery.
            Assert.That(MobileDriveInputPolicy.TiltCruiseThrottle,
                Is.GreaterThan(VehicleRecoveryPolicy.StuckDriveInputThreshold));
        }
    }
}
