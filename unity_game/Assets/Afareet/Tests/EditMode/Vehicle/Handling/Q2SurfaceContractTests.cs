using System;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>
    /// Q2 surfaces (NFS section 3): asphalt vs wet vs Q1 shoulder vs
    /// dirt/sand, each with distinct grip, sound, vibration and spray.
    /// Source contract only; Q2 acceptance is owner-judged device video.
    /// </summary>
    public sealed class Q2SurfaceContractTests
    {
        private static readonly HandlingSurface[] AllSurfaces =
        {
            HandlingSurface.Asphalt, HandlingSurface.WetAsphalt,
            HandlingSurface.Sand, HandlingSurface.Gravel,
            HandlingSurface.BoostPad, HandlingSurface.Slippery,
            HandlingSurface.Shoulder, HandlingSurface.Dirt
        };

        [Test]
        public void GripOrdering_AsphaltShoulderWetDirtSandSlippery()
        {
            float Grip(HandlingSurface s) =>
                SurfaceGripPolicy.ResponseFor(s).GripMultiplier;
            Assert.That(Grip(HandlingSurface.Asphalt),
                Is.GreaterThan(Grip(HandlingSurface.Shoulder)));
            Assert.That(Grip(HandlingSurface.Shoulder),
                Is.GreaterThan(Grip(HandlingSurface.Gravel)));
            Assert.That(Grip(HandlingSurface.Gravel),
                Is.GreaterThan(Grip(HandlingSurface.WetAsphalt)));
            Assert.That(Grip(HandlingSurface.WetAsphalt),
                Is.GreaterThan(Grip(HandlingSurface.Dirt)));
            Assert.That(Grip(HandlingSurface.Dirt),
                Is.GreaterThan(Grip(HandlingSurface.Sand)));
            Assert.That(Grip(HandlingSurface.Sand),
                Is.GreaterThan(Grip(HandlingSurface.Slippery)));
        }

        [Test]
        public void Shoulder_PunishesWithoutSandBog_Q1UsableStrip()
        {
            var shoulder = SurfaceGripPolicy.ResponseFor(HandlingSurface.Shoulder);
            var sand = SurfaceGripPolicy.ResponseFor(HandlingSurface.Sand);
            var asphalt = SurfaceGripPolicy.ResponseFor(HandlingSurface.Asphalt);
            Assert.That(shoulder.RollingDragMetersPerSecondSquared,
                Is.GreaterThan(asphalt.RollingDragMetersPerSecondSquared));
            Assert.That(shoulder.RollingDragMetersPerSecondSquared,
                Is.LessThan(sand.RollingDragMetersPerSecondSquared * 0.5f));
            Assert.That(shoulder.AccelerationMultiplier,
                Is.GreaterThan(sand.AccelerationMultiplier));
            Assert.That(shoulder.SteeringMultiplier,
                Is.GreaterThan(sand.SteeringMultiplier));
        }

        [Test]
        public void Dirt_BetweenGravelAndSand()
        {
            var dirt = SurfaceGripPolicy.ResponseFor(HandlingSurface.Dirt);
            var gravel = SurfaceGripPolicy.ResponseFor(HandlingSurface.Gravel);
            var sand = SurfaceGripPolicy.ResponseFor(HandlingSurface.Sand);
            Assert.That(dirt.RollingDragMetersPerSecondSquared,
                Is.InRange(gravel.RollingDragMetersPerSecondSquared,
                    sand.RollingDragMetersPerSecondSquared));
            Assert.That(dirt.SprayIntensity, Is.GreaterThan(0f));
        }

        [Test]
        public void EverySurface_DistinctSoundVibrationSprayHook()
        {
            var keys = new System.Collections.Generic.HashSet<string>();
            foreach (var surface in AllSurfaces)
            {
                var presentation = SurfaceGripPolicy.PresentationFor(surface);
                Assert.That(presentation.SoundLoopKey, Is.Not.Null.And.Not.Empty,
                    surface.ToString());
                Assert.That(keys.Add(presentation.SoundLoopKey), Is.True,
                    "duplicate sound key for " + surface);
                Assert.That(presentation.VibrationIntensity01, Is.InRange(0f, 1f));
                Assert.That(presentation.VibrationFrequencyHz, Is.GreaterThan(0f));
                Assert.That(presentation.SprayIntensity01, Is.InRange(0f, 1f));
            }

            // Shoulder rumble is the strongest warning; wet throws water,
            // dirt/sand throw dust/sand, dry asphalt throws nothing.
            var shoulder = SurfaceGripPolicy.PresentationFor(HandlingSurface.Shoulder);
            foreach (var surface in AllSurfaces)
                Assert.That(shoulder.VibrationIntensity01,
                    Is.GreaterThanOrEqualTo(
                        SurfaceGripPolicy.PresentationFor(surface).VibrationIntensity01));
            Assert.That(SurfaceGripPolicy.PresentationFor(HandlingSurface.WetAsphalt).SprayKind,
                Is.EqualTo(SurfaceSprayKind.Water));
            Assert.That(SurfaceGripPolicy.PresentationFor(HandlingSurface.Dirt).SprayKind,
                Is.EqualTo(SurfaceSprayKind.Dust));
            Assert.That(SurfaceGripPolicy.PresentationFor(HandlingSurface.Sand).SprayKind,
                Is.EqualTo(SurfaceSprayKind.Sand));
            Assert.That(SurfaceGripPolicy.PresentationFor(HandlingSurface.Asphalt).SprayKind,
                Is.EqualTo(SurfaceSprayKind.None));
        }

        [Test]
        public void PresentationAtSpeed_ParkedSilent_NaNSafe()
        {
            var parked = SurfaceGripPolicy.PresentationAtSpeed(HandlingSurface.Sand, 0f);
            Assert.That(parked.VibrationIntensity01, Is.EqualTo(0f));
            Assert.That(parked.SprayIntensity01, Is.EqualTo(0f));
            var fast = SurfaceGripPolicy.PresentationAtSpeed(HandlingSurface.Sand, 30f);
            Assert.That(fast.SprayIntensity01, Is.EqualTo(1f).Within(0.0001f));
            var nan = SurfaceGripPolicy.PresentationAtSpeed(
                HandlingSurface.WetAsphalt, float.NaN);
            Assert.That(float.IsNaN(nan.VibrationIntensity01), Is.False);
            Assert.That(float.IsNaN(nan.SprayIntensity01), Is.False);
        }

        [Test]
        public void NameClassification_SpecificBeatsSubstring()
        {
            HandlingSurface Classify(string name) =>
                ArcadeGroundSurfaceSensor.ClassifyHandlingSurfaceName(name, false);
            Assert.That(Classify("OffRoad Patch"), Is.EqualTo(HandlingSurface.Dirt));
            Assert.That(Classify("RoadShoulder L"), Is.EqualTo(HandlingSurface.Shoulder));
            Assert.That(Classify("Rumble Strip"), Is.EqualTo(HandlingSurface.Shoulder));
            Assert.That(Classify("WetRoad 03"), Is.EqualTo(HandlingSurface.WetAsphalt));
            Assert.That(Classify("Puddle"), Is.EqualTo(HandlingSurface.WetAsphalt));
            Assert.That(Classify("Dirt Track"), Is.EqualTo(HandlingSurface.Dirt));
            Assert.That(Classify("Gravel Trap"), Is.EqualTo(HandlingSurface.Gravel));
            Assert.That(Classify("Desert Ground"), Is.EqualTo(HandlingSurface.Sand));
            Assert.That(Classify("Road 07"), Is.EqualTo(HandlingSurface.Asphalt));
            Assert.That(Classify("Mystery Slab"), Is.EqualTo(HandlingSurface.Dirt));
            Assert.That(
                ArcadeGroundSurfaceSensor.ClassifyHandlingSurfaceName("Road 07", true),
                Is.EqualTo(HandlingSurface.WetAsphalt));
        }

        [Test]
        public void Marker_HandlingOverrideSyncsLegacyKind_RejectsInvalid()
        {
            var go = new GameObject("Shoulder Marker");
            try
            {
                var marker = go.AddComponent<ArcadeSurfaceMarker>();
                marker.ConfigureHandling(HandlingSurface.Shoulder);
                Assert.That(marker.HandlingSurface, Is.EqualTo(HandlingSurface.Shoulder));
                Assert.That(marker.SurfaceKind, Is.EqualTo(ArcadeSurfaceKind.OffRoad));
                marker.ConfigureHandling(HandlingSurface.WetAsphalt);
                Assert.That(marker.SurfaceKind, Is.EqualTo(ArcadeSurfaceKind.Slippery));
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => marker.ConfigureHandling((HandlingSurface)99));
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => marker.Configure((ArcadeSurfaceKind)99));
                var revision = marker.Revision;
                marker.Configure(ArcadeSurfaceKind.Asphalt);
                Assert.That(marker.HasHandlingSurfaceOverride, Is.False);
                Assert.That(marker.Revision, Is.GreaterThan(revision));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NonFiniteInputs_NeverPoisonResponseOrBlend()
        {
            var wetNaN = SurfaceGripPolicy.ResponseAtSpeed(
                HandlingSurface.WetAsphalt, float.NaN);
            Assert.That(float.IsNaN(wetNaN.GripMultiplier), Is.False);

            var poisoned = new SurfaceResponse(
                float.NaN, float.PositiveInfinity, float.NaN, float.NaN,
                float.NaN, float.NaN, float.NaN);
            var blended = SurfaceGripPolicy.Blend(
                poisoned, SurfaceGripPolicy.ResponseFor(HandlingSurface.Sand), 0.5f);
            Assert.That(float.IsNaN(blended.GripMultiplier), Is.False);
            Assert.That(float.IsNaN(blended.RollingDragMetersPerSecondSquared), Is.False);
            Assert.That(blended.SprayIntensity, Is.InRange(0f, 1f));

            // NaN dt holds the blend instead of snapping grip back to 0.
            Assert.That(SurfaceGripPolicy.AdvanceBlend(0.5f, float.NaN),
                Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(SurfaceGripPolicy.AdvanceBlend(float.NaN, 0.1f),
                Is.InRange(0f, 1f));
            Assert.That(SurfaceGripPolicy.AdvanceBlend(0.5f, float.PositiveInfinity),
                Is.EqualTo(1f));
        }

        [Test]
        public void UnknownEnumCast_DegradesInsteadOfThrowingInTick()
        {
            var response = SurfaceGripPolicy.ResponseFor((HandlingSurface)99);
            Assert.That(response.GripMultiplier, Is.EqualTo(1f));
            Assert.That(SurfaceGripPolicy.IsKnownSurface((HandlingSurface)99), Is.False);
            Assert.That(
                SurfaceGripPolicy.FromArcadeSurface((ArcadeSurfaceKind)99, false),
                Is.EqualTo(HandlingSurface.Asphalt));
        }

        [Test]
        public void ConfigureProbe_RejectsNaNAndInfinity()
        {
            var go = new GameObject("Probe");
            try
            {
                var sensor = go.AddComponent<ArcadeGroundSurfaceSensor>();
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => sensor.ConfigureProbe(float.NaN, 1f, ~0));
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => sensor.ConfigureProbe(0.1f, float.PositiveInfinity, ~0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
