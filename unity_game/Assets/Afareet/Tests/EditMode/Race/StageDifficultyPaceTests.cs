using Afareet.Race;
using NUnit.Framework;

namespace Afareet.Tests.Race
{
    /// <summary>Stage RivalPaceScale difficulty wiring in RivalPacePolicy.</summary>
    public sealed class StageDifficultyPaceTests
    {
        [Test]
        public void ScaledBasePace_StageOneScaleIsIdentity()
        {
            for (var rival = 0; rival < 3; rival++)
            {
                Assert.That(RivalPacePolicy.ScaledBasePace(rival, 1f),
                    Is.EqualTo(RivalPacePolicy.BasePace(rival)).Within(.0001f));
            }
        }

        [Test]
        public void ScaledBasePace_HarderStageLiftsEveryRival()
        {
            for (var rival = 0; rival < 3; rival++)
            {
                Assert.That(RivalPacePolicy.ScaledBasePace(rival, 1.10f),
                    Is.GreaterThan(RivalPacePolicy.ScaledBasePace(rival, 1.03f)));
                Assert.That(RivalPacePolicy.ScaledBasePace(rival, 1.03f),
                    Is.GreaterThan(RivalPacePolicy.BasePace(rival)));
            }
        }

        [Test]
        public void EffectivePace_ScaleAppliesAndClampStillProtectsPlayer()
        {
            // Slowest rival on the hardest stage is clearly faster than
            // stage 1, fastest rival still caps below full throttle.
            Assert.That(RivalPacePolicy.EffectivePace(0, 0f, 1.10f),
                Is.GreaterThan(RivalPacePolicy.EffectivePace(0, 0f, 1f)));
            Assert.That(RivalPacePolicy.EffectivePace(2, -500f, 1.15f),
                Is.LessThanOrEqualTo(.97f));
            Assert.That(RivalPacePolicy.EffectivePace(0, 500f, .85f),
                Is.GreaterThanOrEqualTo(.70f));
        }

        [Test]
        public void EffectivePace_InvalidScaleFallsBackToBaseline()
        {
            Assert.That(RivalPacePolicy.EffectivePace(1, 0f, float.NaN),
                Is.EqualTo(RivalPacePolicy.EffectivePace(1, 0f)).Within(.0001f));
            Assert.That(RivalPacePolicy.ScaledBasePace(1, float.PositiveInfinity),
                Is.EqualTo(RivalPacePolicy.BasePace(1)).Within(.0001f));
            // Out-of-range scales clamp instead of exploding pace.
            Assert.That(RivalPacePolicy.ScaledBasePace(1, 5f),
                Is.EqualTo(RivalPacePolicy.ScaledBasePace(1, 1.15f)).Within(.0001f));
        }
    }
}
