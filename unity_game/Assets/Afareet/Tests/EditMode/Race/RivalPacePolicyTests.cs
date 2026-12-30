using Afareet.Race;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Race
{
    public sealed class RivalPacePolicyTests
    {
        [Test]
        public void BasePace_IsSpreadAndBelowPlayerCeiling()
        {
            Assert.That(RivalPacePolicy.BasePace(0), Is.LessThan(RivalPacePolicy.BasePace(1)));
            Assert.That(RivalPacePolicy.BasePace(1), Is.LessThan(RivalPacePolicy.BasePace(2)));
            // Fastest rival stays below full-throttle player (1.0) and at/below cruise (.92).
            Assert.That(RivalPacePolicy.BasePace(2), Is.LessThanOrEqualTo(.92f));
        }

        [Test]
        public void RubberBand_DeadbandIsNeutral()
        {
            Assert.That(RivalPacePolicy.RubberBandMultiplier(0f), Is.EqualTo(1f).Within(.0001f));
            Assert.That(RivalPacePolicy.RubberBandMultiplier(15f), Is.EqualTo(1f).Within(.0001f));
            Assert.That(RivalPacePolicy.RubberBandMultiplier(-15f), Is.EqualTo(1f).Within(.0001f));
        }

        [Test]
        public void RubberBand_RunawayRivalEasesOff_ChaserPushes()
        {
            Assert.That(RivalPacePolicy.RubberBandMultiplier(120f),
                Is.EqualTo(RivalPacePolicy.AheadPaceMultiplier).Within(.0001f));
            Assert.That(RivalPacePolicy.RubberBandMultiplier(-120f),
                Is.EqualTo(RivalPacePolicy.BehindPaceMultiplier).Within(.0001f));
            // Monotonic between deadband and full gap.
            Assert.That(RivalPacePolicy.RubberBandMultiplier(50f),
                Is.LessThan(1f).And.GreaterThan(RivalPacePolicy.AheadPaceMultiplier));
        }

        [Test]
        public void EffectivePace_NeverTrivialNeverUnbeatable()
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.That(RivalPacePolicy.EffectivePace(i, 500f), Is.GreaterThanOrEqualTo(.70f));
                Assert.That(RivalPacePolicy.EffectivePace(i, -500f), Is.LessThanOrEqualTo(.97f));
            }
            // Even a pushed fastest rival cannot exceed the player's ceiling.
            Assert.That(RivalPacePolicy.EffectivePace(2, -500f), Is.LessThan(1f));
        }

        [Test]
        public void CapThrottle_CapsDriveButNotBraking()
        {
            Assert.That(RivalPacePolicy.CapThrottle(1f, .85f), Is.EqualTo(.85f).Within(.0001f));
            Assert.That(RivalPacePolicy.CapThrottle(.5f, .85f), Is.EqualTo(.5f).Within(.0001f));
            Assert.That(RivalPacePolicy.CapThrottle(-.6f, .85f), Is.EqualTo(-.6f).Within(.0001f));
        }

        [Test]
        public void GuidanceArrow_PointsAtGateAndScalesWithDistance()
        {
            Assert.That(GuidanceArrowPolicy.TargetYawDegrees(Vector3.zero, Vector3.forward * 10f),
                Is.EqualTo(0f).Within(.001f));
            Assert.That(GuidanceArrowPolicy.TargetYawDegrees(Vector3.zero, Vector3.right * 10f),
                Is.EqualTo(90f).Within(.001f));
            Assert.That(GuidanceArrowPolicy.TargetYawDegrees(Vector3.zero, Vector3.back * 10f),
                Is.EqualTo(180f).Within(.001f).Or.EqualTo(-180f).Within(.001f));
            Assert.That(GuidanceArrowPolicy.ScaleForDistance(100f),
                Is.GreaterThan(GuidanceArrowPolicy.ScaleForDistance(5f)));
        }
    }
}
