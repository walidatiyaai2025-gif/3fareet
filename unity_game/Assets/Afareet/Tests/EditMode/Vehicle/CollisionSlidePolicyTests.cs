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
            // Into-wall component stripped, plus small separation along the
            // normal (0,-1) so contact breaks instead of friction-locking.
            Assert.That(result.VelocityZ, Is.EqualTo(
                -CollisionSlidePolicy.ScrapeSeparationSpeedMetersPerSecond).Within(.0001f));
        }

        [Test]
        public void Scrape_NoseInWedge_PushesBackAlongNormal()
        {
            // Pinned nose-in: no tangential speed, throttle holding it at 0.
            var result = CollisionSlidePolicy.ResolveScrape(0f, 0.5f, 0f, -1f);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.VelocityZ, Is.EqualTo(
                -CollisionSlidePolicy.WedgePushbackSpeedMetersPerSecond).Within(.0001f));
            Assert.That(result.Speed, Is.GreaterThan(1f));
        }

        [Test]
        public void Scrape_NoseInWedge_SlidesAlongBarrierTowardSteer()
        {
            // Pinned nose-in against a wall ahead (normal -Z), facing +Z.
            // Pushback alone re-pins under throttle; the scrape must also
            // slide along the barrier toward the steer side.
            var right = CollisionSlidePolicy.ResolveScrape(0f, 0.5f, 0f, -1f, 0f, 1f, 1f);
            Assert.That(right.VelocityX, Is.EqualTo(
                CollisionSlidePolicy.WedgeEscapeSpeedMetersPerSecond).Within(.0001f));
            Assert.That(right.VelocityZ, Is.EqualTo(
                -CollisionSlidePolicy.WedgePushbackSpeedMetersPerSecond).Within(.0001f));
            var left = CollisionSlidePolicy.ResolveScrape(0f, 0.5f, 0f, -1f, 0f, 1f, -1f);
            Assert.That(left.VelocityX, Is.EqualTo(
                -CollisionSlidePolicy.WedgeEscapeSpeedMetersPerSecond).Within(.0001f));
        }

        [Test]
        public void RetainedFloorRatio_SteeperAndSlowerHitsKeepLess()
        {
            var graze = CollisionSlidePolicy.RetainedFloorRatio(0f, 30f);
            var angled = CollisionSlidePolicy.RetainedFloorRatio(0.7f, 30f);
            var headOn = CollisionSlidePolicy.RetainedFloorRatio(1f, 30f);
            Assert.That(graze, Is.GreaterThan(angled));
            Assert.That(angled, Is.GreaterThan(headOn));
            Assert.That(headOn, Is.EqualTo(
                CollisionSlidePolicy.MinimumRetainedSpeedRatio).Within(.0001f));
            Assert.That(CollisionSlidePolicy.RetainedFloorRatio(1f, 10f),
                Is.LessThan(headOn));
        }

        [Test]
        public void HeadOnAtSpeed_DeflectsSidewaysTowardSteer_NeverZeroes()
        {
            // 30 m/s dead head-on, steering right: must keep floor speed and
            // gain a rightward (+X) component instead of bouncing straight back.
            var right = CollisionSlidePolicy.ResolveImpact(0f, 30f, 0f, -1f, 0f, 1f, 1f);
            Assert.That(right.Applied, Is.True);
            Assert.That(right.Speed, Is.GreaterThanOrEqualTo(
                30f * CollisionSlidePolicy.MinimumRetainedSpeedRatio - .001f));
            Assert.That(right.VelocityX, Is.GreaterThan(1f));

            var left = CollisionSlidePolicy.ResolveImpact(0f, 30f, 0f, -1f, 0f, 1f, -1f);
            Assert.That(left.VelocityX, Is.LessThan(-1f));
            Assert.That(left.Speed, Is.EqualTo(right.Speed).Within(.001f));
        }

        [Test]
        public void LowSpeedTrueHeadOn_MayStop()
        {
            // Parking-speed head-on is the one hit allowed to kill momentum.
            var result = CollisionSlidePolicy.ResolveImpact(0f, 4f, 0f, -1f, 0f, 1f, 1f);
            Assert.That(result.Applied, Is.True);
            Assert.That(result.Speed, Is.LessThan(1f));
        }

        [Test]
        public void AngledHit_KeepsMoreThanHeadOnFloor()
        {
            // 45-degree hit at 30 m/s keeps well over the head-on floor.
            var v = 30f / 1.41421356f;
            var result = CollisionSlidePolicy.ResolveImpact(v, v, 0f, -1f, 0f, 1f, 0f);
            Assert.That(result.Speed, Is.GreaterThan(30f * 0.5f));
            Assert.That(result.Speed, Is.LessThanOrEqualTo(30f));
        }

        [Test]
        public void AggregateNormal_CornerBisector_AndOppositeCancels()
        {
            var xs = new[] { 0f, -1f };
            var zs = new[] { -1f, 0f };
            Assert.That(CollisionSlidePolicy.AggregateNormal(xs, zs, 2, out var nx, out var nz),
                Is.True);
            Assert.That(nx, Is.EqualTo(-0.7071f).Within(.001f));
            Assert.That(nz, Is.EqualTo(-0.7071f).Within(.001f));

            var oppositeX = new[] { 1f, -1f };
            var oppositeZ = new[] { 0f, 0f };
            Assert.That(CollisionSlidePolicy.AggregateNormal(
                oppositeX, oppositeZ, 2, out _, out _), Is.False);
            Assert.That(CollisionSlidePolicy.AggregateNormal(xs, zs, 0, out _, out _), Is.False);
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
            // Cruise pace exists only as an explicit opt-in; with
            // auto-accelerate off (the default) throttle is zero.
            Assert.That(MobileDriveInputPolicy.ResolveCruiseThrottle(false),
                Is.EqualTo(0f));
            Assert.That(MobileDriveInputPolicy.ResolveCruiseThrottle(true),
                Is.GreaterThanOrEqualTo(.9f));
            Assert.That(MobileDriveInputPolicy.TouchSteerMagnitude, Is.GreaterThanOrEqualTo(.9f));
            // Cruise throttle must count as drive intent for stuck recovery.
            Assert.That(MobileDriveInputPolicy.TiltCruiseThrottle,
                Is.GreaterThan(VehicleRecoveryPolicy.StuckDriveInputThreshold));
        }
    }
}
