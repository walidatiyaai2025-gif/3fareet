using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    public sealed class ChaseCameraRigPolicyTests
    {
        [Test]
        public void DampingFactorIsFrameRateIndependent()
        {
            var oneStep = ChaseCameraRigPolicy.DampingFactor(7f, 1f / 30f);
            var remaining = 1f;
            for (var i = 0; i < 4; i++)
                remaining *= 1f - ChaseCameraRigPolicy.DampingFactor(7f, 1f / 120f);

            Assert.That(1f - remaining, Is.EqualTo(oneStep).Within(0.0001f));
            Assert.That(ChaseCameraRigPolicy.DampingFactor(7f, 0f), Is.EqualTo(0f));
        }

        [Test]
        public void FieldOfViewWidensWithSpeedAndCapsAtNitro()
        {
            float Resolve(float speed01, bool nitro, bool drift) =>
                ChaseCameraRigPolicy.ResolveFieldOfView(62f, 70f, 74f, 1.5f, speed01, nitro, drift);

            Assert.That(Resolve(0f, false, false), Is.EqualTo(62f).Within(0.001f));
            Assert.That(Resolve(0.5f, false, false), Is.EqualTo(66f).Within(0.001f));
            Assert.That(Resolve(1f, false, false), Is.EqualTo(70f).Within(0.001f));
            Assert.That(Resolve(0f, true, false), Is.EqualTo(74f).Within(0.001f));
            Assert.That(Resolve(1f, false, true), Is.EqualTo(71.5f).Within(0.001f));
            Assert.That(Resolve(1f, true, true), Is.EqualTo(74f).Within(0.001f));
        }

        [Test]
        public void OffsetStretchesBackAndUpAtSpeed()
        {
            var rest = ChaseCameraRigPolicy.ResolveOffset(new Vector3(0f, 2.9f, -6.2f), 0f, 0.8f, 0.3f);
            var fast = ChaseCameraRigPolicy.ResolveOffset(new Vector3(0f, 2.9f, -6.2f), 1f, 0.8f, 0.3f);

            Assert.That(rest.y, Is.EqualTo(2.9f).Within(0.001f));
            Assert.That(rest.z, Is.EqualTo(-6.2f).Within(0.001f));
            Assert.That(fast.y, Is.EqualTo(3.2f).Within(0.001f));
            Assert.That(fast.z, Is.EqualTo(-7f).Within(0.001f));
        }

        [Test]
        public void DesiredPositionIgnoresVehiclePitchAndRoll()
        {
            var target = new Vector3(10f, 1f, 20f);
            var offset = new Vector3(0f, 2.9f, -6.2f);
            var level = ChaseCameraRigPolicy.ResolveDesiredPosition(target, Vector3.forward, offset);
            var pitched = ChaseCameraRigPolicy.ResolveDesiredPosition(
                target, new Vector3(0f, 0.8f, 0.6f), offset);

            Assert.That(level.x, Is.EqualTo(10f).Within(0.001f));
            Assert.That(level.y, Is.EqualTo(3.9f).Within(0.001f));
            Assert.That(level.z, Is.EqualTo(13.8f).Within(0.001f));
            Assert.That(Vector3.Distance(level, pitched), Is.LessThan(0.001f));
        }

        [Test]
        public void DesiredPositionFollowsHeadingYaw()
        {
            var desired = ChaseCameraRigPolicy.ResolveDesiredPosition(
                Vector3.zero, Vector3.right, new Vector3(0f, 2.9f, -6.2f));

            Assert.That(desired.x, Is.EqualTo(-6.2f).Within(0.001f));
            Assert.That(desired.y, Is.EqualTo(2.9f).Within(0.001f));
            Assert.That(desired.z, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void ObstructionPullsInImmediatelyAndRecoversSlowly()
        {
            var pulledIn = ChaseCameraRigPolicy.ResolveObstructedDistance(
                7f, 7f, 3f, 0.18f, 0.35f, 3.5f, 1f / 60f);
            var recovered = ChaseCameraRigPolicy.ResolveObstructedDistance(
                2.82f, 7f, -1f, 0.18f, 0.35f, 3.5f, 1f / 60f);

            // Pull-in lands on the safe distance in the same frame so the
            // occluder never clips the near plane...
            Assert.That(pulledIn, Is.EqualTo(2.82f).Within(0.001f));
            // ...but recovery only takes a small step per frame.
            Assert.That(recovered, Is.GreaterThan(2.82f));
            Assert.That(recovered, Is.LessThan(3.2f));
        }

        [Test]
        public void ObstructionNeverExceedsDesiredOrMinimum()
        {
            var clear = ChaseCameraRigPolicy.ResolveObstructedDistance(
                7f, 7f, -1f, 0.18f, 0.35f, 3.5f, 1f / 60f);
            var blocked = ChaseCameraRigPolicy.ResolveObstructedDistance(
                0.35f, 7f, 0.1f, 0.18f, 0.35f, 3.5f, 1f);

            Assert.That(clear, Is.EqualTo(7f).Within(0.001f));
            Assert.That(blocked, Is.EqualTo(0.35f).Within(0.001f));
        }

        [Test]
        public void ConfigDefaultsSitInsideClosurePlanTargets()
        {
            var config = ScriptableObject.CreateInstance<ChaseCameraConfig>();
            try
            {
                Assert.That(config.IsValid(out var error), Is.True, error);
                Assert.That(-config.offset.z, Is.InRange(5.5f, 7f));
                Assert.That(config.offset.y, Is.InRange(2.6f, 3.2f));
                Assert.That(config.normalFieldOfView, Is.InRange(58f, 64f));
                Assert.That(config.highSpeedFieldOfView, Is.InRange(74f, 78f)); // Q3: 62->78 ladder
                Assert.That(config.lookHeightMeters, Is.EqualTo(1f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void ConfigRejectsNarrowingFieldOfView()
        {
            var config = ScriptableObject.CreateInstance<ChaseCameraConfig>();
            try
            {
                config.highSpeedFieldOfView = config.normalFieldOfView - 1f;
                Assert.That(config.IsValid(out var error), Is.False);
                StringAssert.Contains("widen", error);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }
    }
}
