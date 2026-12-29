using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    /// <summary>
    /// Q3-CAMERA-001 contract: composed FOV ceiling, gantry clearance,
    /// subtle shake caps, reduced-motion zeroes and obstruction tuning.
    /// Static/device evidence only — gate PASS still needs owner-judged
    /// real-device video.
    /// </summary>
    public sealed class Q3CameraFeelContractTests
    {
        [Test]
        public void ComposedFieldOfViewNeverExceedsQ3Ceiling()
        {
            // Worst-case stack: nitro baseline 74 + presentation 3
            // + impact 3.2 + nitro punch 3.5 previously reached ~84.
            var composed = 74f;
            composed = ChaseCameraConfig.ClampComposedFieldOfView(composed + 3f);
            composed = ChaseCameraConfig.ClampComposedFieldOfView(composed + 3.2f);
            composed = ChaseCameraConfig.ClampComposedFieldOfView(composed + 3.5f);
            Assert.That(composed, Is.EqualTo(78f).Within(0.001f));
            Assert.That(ChaseCameraConfig.MaxComposedFieldOfView, Is.EqualTo(78f));
        }

        [Test]
        public void ComposedClampNeverRaisesOrPropagatesNonFinite()
        {
            Assert.That(
                ChaseCameraConfig.ClampComposedFieldOfView(50f),
                Is.EqualTo(50f).Within(0.001f));
            Assert.That(
                ChaseCameraConfig.ClampComposedFieldOfView(float.NaN),
                Is.EqualTo(ChaseCameraConfig.FallbackFieldOfView));
            Assert.That(
                ChaseCameraConfig.ClampComposedFieldOfView(float.PositiveInfinity),
                Is.EqualTo(ChaseCameraConfig.FallbackFieldOfView));
        }

        [Test]
        public void ConfigRejectsNitroFovAboveCeilingAndRigAboveGantry()
        {
            var config = ScriptableObject.CreateInstance<ChaseCameraConfig>();
            try
            {
                Assert.That(config.IsValid(out var error), Is.True, error);
                // Default rig (2.9 + 0.3) clears the 5.0 m soffit cap.
                Assert.That(
                    config.offset.y + config.highSpeedExtraHeight,
                    Is.LessThanOrEqualTo(ChaseCameraConfig.MaxRigHeightMeters));
                Assert.That(
                    ChaseCameraConfig.MaxRigHeightMeters
                        + CameraObstructionPass.ProbeRadius
                        + CameraFeelPass.MaxShakeVerticalMeters,
                    Is.LessThan(ChaseCameraConfig.LowestGantrySoffitMeters));

                config.nitroFieldOfView = 79f;
                Assert.That(config.IsValid(out error), Is.False);
                StringAssert.Contains("78", error);

                config.nitroFieldOfView = 74f;
                config.offset.y = 4.5f;
                Assert.That(config.IsValid(out error), Is.False);
                StringAssert.Contains("gantry", error);

                config.offset.y = 2.9f;
                config.normalFieldOfView = float.NaN;
                Assert.That(config.IsValid(out error), Is.False);
                StringAssert.Contains("finite", error);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void ShakeStaysSubtleAtFullAmplitude()
        {
            var offset = CameraFeelPass.ShakeOffset(1f, 0f, 1f);
            Assert.That(
                Mathf.Abs(offset.x),
                Is.LessThanOrEqualTo(CameraFeelPass.MaxShakeLateralMeters + 0.0001f));
            Assert.That(
                Mathf.Abs(offset.y),
                Is.LessThanOrEqualTo(CameraFeelPass.MaxShakeVerticalMeters + 0.0001f));
            Assert.That(offset.z, Is.EqualTo(0f));
            Assert.That(
                Mathf.Abs(CameraFeelPass.ShakeRollDegrees(1f, 1f)),
                Is.LessThanOrEqualTo(CameraFeelPass.MaxShakeRollDegrees + 0.0001f));
            // Non-finite amplitude can never shake the camera.
            Assert.That(CameraFeelPass.ShakeOffset(1f, 1f, float.NaN), Is.EqualTo(Vector3.zero));
            Assert.That(CameraFeelPass.ShakeRollDegrees(1f, float.NaN), Is.EqualTo(0f));
        }

        [Test]
        public void ReducedMotionZeroesPresentationAndImpactKicks()
        {
            Assert.That(
                CameraPresentationPulse.TargetOffset(true, 1f, true, reducedMotion: true),
                Is.EqualTo(0f));
            Assert.That(
                CameraImpactAccessibilityPass.ImpactKick(40f, reducedMotion: true),
                Is.EqualTo(0f));
            // Post-FX policy zeroes shake, nitro punch and speed lines.
            Assert.That(PostFxPolicy.ShakeAmplitude(1f, true), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.NitroFovPunch(1f, true), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.SpeedLineIntensity(220f, true, true, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void PresentationKickNeedsNitroEnergy()
        {
            Assert.That(
                CameraPresentationPulse.TargetOffset(true, 0f, false, reducedMotion: false),
                Is.EqualTo(0f));
            Assert.That(
                CameraPresentationPulse.TargetOffset(true, 0.5f, true, reducedMotion: false),
                Is.EqualTo(3f).Within(0.001f));
            Assert.That(
                CameraImpactAccessibilityPass.ImpactKick(40f, reducedMotion: false),
                Is.EqualTo(3.2f).Within(0.001f));
        }

        [Test]
        public void ObstructionPaddingClearsNearPlane()
        {
            // Bootstrap near plane is 0.15 m; padding must exceed it.
            Assert.That(CameraObstructionPass.SurfacePadding, Is.GreaterThan(0.15f));
            Assert.That(CameraObstructionPass.ProbeRadius, Is.GreaterThan(0f));
            Assert.That(CameraObstructionPass.MinimumDistance, Is.GreaterThan(0f));
            Assert.That(CameraObstructionPass.RecoverRatePerSecond, Is.GreaterThan(0f));
        }
    }
}
