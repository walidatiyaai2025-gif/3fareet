using Afareet.Rendering;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class DynamicResolutionPolicyTests
    {
        private const float Frame60 = 1f / 60f;

        private static DynamicResolutionPolicy Policy60() => new(60, 1f, .7f, 1f);

        private static DynamicResolutionAction Run(
            DynamicResolutionPolicy policy, float frameMs, float seconds)
        {
            var action = DynamicResolutionAction.None;
            var frames = (int)(seconds * 60f);
            for (var i = 0; i < frames; i++)
            {
                var result = policy.Tick(frameMs, Frame60);
                if (result != DynamicResolutionAction.None) action = result;
            }
            return action;
        }

        [Test]
        public void SustainedOverBudgetScalesDownToFloor()
        {
            var policy = Policy60();
            Run(policy, 25f, 10f); // 25 ms vs 16.7 ms budget
            Assert.That(policy.CurrentScale, Is.EqualTo(.7f).Within(.001f));
        }

        [Test]
        public void InsideDeadbandDoesNothing()
        {
            var policy = Policy60();
            var action = Run(policy, 16.7f, 5f);
            Assert.That(action, Is.EqualTo(DynamicResolutionAction.None));
            Assert.That(policy.CurrentScale, Is.EqualTo(1f).Within(.001f));
        }

        [Test]
        public void HeadroomRecoversScaleSlowly()
        {
            var policy = Policy60();
            Run(policy, 25f, 10f);
            Assert.That(policy.CurrentScale, Is.EqualTo(.7f).Within(.001f));
            Run(policy, 8f, 3f);
            // Recovery is rate-limited: some, but not all the way back.
            Assert.That(policy.CurrentScale, Is.GreaterThan(.7f));
            Assert.That(policy.CurrentScale, Is.LessThan(1f));
            Run(policy, 8f, 30f);
            Assert.That(policy.CurrentScale, Is.EqualTo(1f).Within(.001f));
        }

        [Test]
        public void PinnedAtFloorOverBudgetRequestsTierStepDown()
        {
            var policy = Policy60();
            var action = Run(policy, 30f, 30f);
            Assert.That(action, Is.EqualTo(DynamicResolutionAction.StepTierDown));
        }

        [Test]
        public void PinnedAtCeilingWithHeadroomRequestsTierStepUp()
        {
            var policy = Policy60();
            var action = Run(policy, 8f, 20f);
            Assert.That(action, Is.EqualTo(DynamicResolutionAction.StepTierUp));
        }

        [Test]
        public void ThirtyFpsTargetToleratesLongerFrames()
        {
            var policy = new DynamicResolutionPolicy(30, .8f, .55f, .8f);
            var action = Run(policy, 25f, 5f); // fine at 30 FPS, over at 60
            Assert.That(action, Is.EqualTo(DynamicResolutionAction.None));
        }

        [Test]
        public void SingleHitchDoesNotCraterScale()
        {
            var policy = Policy60();
            Run(policy, 16f, 2f);
            policy.Tick(500f, Frame60); // loading hitch, clamped in the EMA
            Run(policy, 16f, 1f);
            Assert.That(policy.CurrentScale, Is.GreaterThan(.9f));
        }

        [Test]
        public void InvalidFpsTargetIsRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => new DynamicResolutionPolicy(45, 1f, .7f, 1f));
        }
    }
}
