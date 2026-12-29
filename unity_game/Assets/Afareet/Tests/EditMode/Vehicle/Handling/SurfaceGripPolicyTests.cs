using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class SurfaceGripPolicyTests
    {
        [Test]
        public void WetAsphalt_GripsAndBrakesWorseThanDry()
        {
            var dry = SurfaceGripPolicy.ResponseFor(HandlingSurface.Asphalt);
            var wet = SurfaceGripPolicy.ResponseFor(HandlingSurface.WetAsphalt);
            Assert.That(wet.GripMultiplier, Is.LessThan(dry.GripMultiplier));
            Assert.That(wet.BrakeMultiplier, Is.LessThan(dry.BrakeMultiplier));
            Assert.That(wet.DriftEase, Is.GreaterThan(dry.DriftEase));
            Assert.That(wet.SprayIntensity, Is.GreaterThan(0f));
        }

        [Test]
        public void Sand_BogsTheCarDown()
        {
            var sand = SurfaceGripPolicy.ResponseFor(HandlingSurface.Sand);
            var gravel = SurfaceGripPolicy.ResponseFor(HandlingSurface.Gravel);
            var asphalt = SurfaceGripPolicy.ResponseFor(HandlingSurface.Asphalt);
            Assert.That(
                sand.RollingDragMetersPerSecondSquared,
                Is.GreaterThan(gravel.RollingDragMetersPerSecondSquared));
            Assert.That(
                gravel.RollingDragMetersPerSecondSquared,
                Is.GreaterThan(asphalt.RollingDragMetersPerSecondSquared));
            Assert.That(sand.AccelerationMultiplier, Is.LessThan(asphalt.AccelerationMultiplier));
            Assert.That(sand.SteeringMultiplier, Is.LessThan(asphalt.SteeringMultiplier));
        }

        [Test]
        public void Aquaplaning_FadesWetGripAtSpeedOnly()
        {
            var slowWet = SurfaceGripPolicy.ResponseAtSpeed(HandlingSurface.WetAsphalt, 20f);
            var fastWet = SurfaceGripPolicy.ResponseAtSpeed(
                HandlingSurface.WetAsphalt, SurfaceGripPolicy.AquaplaneFullMetersPerSecond);
            Assert.That(fastWet.GripMultiplier, Is.LessThan(slowWet.GripMultiplier));

            var slowDry = SurfaceGripPolicy.ResponseAtSpeed(HandlingSurface.Asphalt, 20f);
            var fastDry = SurfaceGripPolicy.ResponseAtSpeed(HandlingSurface.Asphalt, 60f);
            Assert.That(fastDry.GripMultiplier, Is.EqualTo(slowDry.GripMultiplier).Within(0.0001f));
        }

        [Test]
        public void ArcadeSurfaceMapping_CoversWetAndSand()
        {
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface(ArcadeSurfaceKind.Asphalt, false),
                Is.EqualTo(HandlingSurface.Asphalt));
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface(ArcadeSurfaceKind.Asphalt, true),
                Is.EqualTo(HandlingSurface.WetAsphalt));
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface(ArcadeSurfaceKind.OffRoad, false),
                Is.EqualTo(HandlingSurface.Sand));
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface(ArcadeSurfaceKind.Boost, false),
                Is.EqualTo(HandlingSurface.BoostPad));
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface(ArcadeSurfaceKind.Slippery, false),
                Is.EqualTo(HandlingSurface.Slippery));
        }

        [Test]
        public void Blend_InterpolatesBetweenSurfaces()
        {
            var asphalt = SurfaceGripPolicy.ResponseFor(HandlingSurface.Asphalt);
            var sand = SurfaceGripPolicy.ResponseFor(HandlingSurface.Sand);
            var mid = SurfaceGripPolicy.Blend(asphalt, sand, 0.5f);
            Assert.That(mid.GripMultiplier, Is.InRange(sand.GripMultiplier, asphalt.GripMultiplier));
            Assert.That(
                SurfaceGripPolicy.Blend(asphalt, sand, 0f).GripMultiplier,
                Is.EqualTo(asphalt.GripMultiplier).Within(0.0001f));
            Assert.That(
                SurfaceGripPolicy.Blend(asphalt, sand, 1f).GripMultiplier,
                Is.EqualTo(sand.GripMultiplier).Within(0.0001f));
        }

        [Test]
        public void AdvanceBlend_CompletesOverBlendWindow()
        {
            var blend = 0f;
            for (var i = 0; i < 60; i++)
                blend = SurfaceGripPolicy.AdvanceBlend(blend, 1f / 60f);
            Assert.That(blend, Is.EqualTo(1f).Within(0.0001f));
        }
    }
}
