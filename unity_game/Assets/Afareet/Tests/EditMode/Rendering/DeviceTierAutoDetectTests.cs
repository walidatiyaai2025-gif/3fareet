using Afareet.Rendering;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    /// <summary>
    /// Playtest regression: Auto showed Low on a capable phone.
    /// Selection() mirrors the shipped config thresholds (reported-RAM
    /// bands); device rows use realistic reported values, not the
    /// marketed RAM on the box.
    /// </summary>
    public sealed class DeviceTierAutoDetectTests
    {
        private static MobileRenderSelection Selection() => new()
        {
            lowBelowSystemMemoryMb = 3072,
            highAtOrAboveSystemMemoryMb = 5120,
            lowBelowGraphicsMemoryMb = 512,
            highAtOrAboveGraphicsMemoryMb = 2048,
            lowBelowShaderLevel = 35,
            highAtOrAboveShaderLevel = 45,
            ultraAtOrAboveSystemMemoryMb = 7168
        };

        private static MobileRenderTier Classify(
            string gpu, int ramMb, int graphicsMb = 1024, int shader = 50,
            int width = 1080, int height = 2400, int refreshHz = 60) =>
            DeviceTierPolicy.Classify(Selection(),
                new DeviceCapabilitySnapshot(
                    gpu, ramMb, graphicsMb, shader, width, height, refreshHz)).Tier;

        // The exact cliffs that produced Auto (Low):
        [TestCase("Mali-G510 MC2", 5600, MobileRenderTier.Mid)]   // was Low (unlisted)
        [TestCase("Mali-G520 MC2", 5600, MobileRenderTier.Mid)]   // was Low (unlisted)
        [TestCase("Mali-G620 MC5", 7600, MobileRenderTier.High)]  // was Low (unlisted)
        [TestCase("Mali-G72 MP3", 3700, MobileRenderTier.Mid)]    // was Low (unlisted)
        [TestCase("Adreno (TM) 613", 3700, MobileRenderTier.Mid)] // 4 GB phone: was Low (RAM floor)
        [TestCase("Mali-G57 MC2", 3700, MobileRenderTier.Mid)]    // 4 GB phone: was Low (RAM floor)
        [TestCase("Adreno (TM) 710", 5600, MobileRenderTier.High)]// 6 GB: was capped Mid
        [TestCase("Adreno (TM) 740", 7600, MobileRenderTier.Ultra)]// 8 GB: was capped High
        [TestCase("Mali-G615 MC6", 5600, MobileRenderTier.High)]
        [TestCase("Xclipse 530", 7600, MobileRenderTier.High)]
        [TestCase("Xclipse 920", 7600, MobileRenderTier.Ultra)]
        [TestCase("Apple A15 GPU", 5600, MobileRenderTier.High)]
        [TestCase("Apple A17 Pro GPU", 7600, MobileRenderTier.Ultra)]
        [TestCase("IMG BXM-8-256", 5600, MobileRenderTier.Mid)]
        public void CapableDevicesAreNotLow(string gpu, int ramMb, MobileRenderTier expected)
        {
            Assert.That(Classify(gpu, ramMb), Is.EqualTo(expected), gpu);
        }

        [TestCase("Mali-G31 MP2", 2800)]        // genuinely weak + small RAM
        [TestCase("Adreno (TM) 506", 3700)]     // old GPU class
        [TestCase("PowerVR Rogue GE8320", 3700)]
        [TestCase("Mali-G51 MP4", 3700)]
        public void GenuinelyWeakDevicesStayLow(string gpu, int ramMb)
        {
            Assert.That(Classify(gpu, ramMb), Is.EqualTo(MobileRenderTier.Low), gpu);
        }

        [Test]
        public void UnknownGpuDefaultsMediumNotLow()
        {
            // Small shared graphics-memory report alone must not force Low.
            Assert.That(Classify("SomeFutureGPU", 5600, graphicsMb: 256),
                Is.EqualTo(MobileRenderTier.Mid));
            Assert.That(Classify("", 0, 0, 0, 0, 0, 0),
                Is.EqualTo(MobileRenderTier.Mid));
            Assert.That(Classify("Mali-Unknown", 5600),
                Is.EqualTo(MobileRenderTier.Mid));
        }

        [Test]
        public void UnknownGpuNeedsAgreeingSignalsForHigh()
        {
            // RAM + shader + 120 Hz panel agree -> High.
            Assert.That(Classify("SomeFutureGPU", 7600, graphicsMb: 512,
                    refreshHz: 120),
                Is.EqualTo(MobileRenderTier.High));
            // Same device at 60 Hz with small graphics memory -> Medium.
            Assert.That(Classify("SomeFutureGPU", 7600, graphicsMb: 512,
                    refreshHz: 60),
                Is.EqualTo(MobileRenderTier.Mid));
            // >1440p panel blocks the promotion (load signal).
            Assert.That(Classify("SomeFutureGPU", 7600, graphicsMb: 4096,
                    width: 1440, height: 3200, refreshHz: 120),
                Is.EqualTo(MobileRenderTier.Mid));
        }

        [Test]
        public void DecisionExplainsItself()
        {
            var capped = DeviceTierPolicy.Classify(Selection(),
                new DeviceCapabilitySnapshot(
                    "Adreno (TM) 740", 3700, 1024, 50, 1080, 2400, 60));
            Assert.That(capped.Tier, Is.EqualTo(MobileRenderTier.Mid));
            Assert.That(capped.GpuTier, Is.EqualTo(MobileRenderTier.Ultra));
            Assert.That(capped.Reason,
                Is.EqualTo(DeviceTierReason.GpuClassCappedByRam));

            var summary = QualityLabels.DetectedDeviceSummary(
                new DeviceCapabilitySnapshot(
                    "Mali-G510 MC2", 5600, 1024, 50, 1080, 2400, 120),
                MobileRenderTier.Mid, arabic: false);
            Assert.That(summary, Does.Contain("Auto (Medium)"));
            Assert.That(summary, Does.Contain("Mali-G510"));
            Assert.That(summary, Does.Contain("120 Hz"));
            foreach (MobileRenderTier tier in
                     System.Enum.GetValues(typeof(MobileRenderTier)))
            {
                Assert.That(QualityLabels.TierDescription(tier, true), Is.Not.Empty);
                Assert.That(QualityLabels.TierDescription(tier, false), Is.Not.Empty);
            }
        }

        // ---- Sustained-only dynamic downgrade -------------------------

        private const float Frame60 = 1f / 60f;

        private static DynamicResolutionAction Run(
            DynamicResolutionPolicy policy, float frameMs, float seconds)
        {
            var action = DynamicResolutionAction.None;
            for (var i = 0; i < (int)(seconds * 60f); i++)
            {
                var result = policy.Tick(frameMs, Frame60);
                if (result != DynamicResolutionAction.None) action = result;
            }
            return action;
        }

        [Test]
        public void MarginalMissNeverStepsTierDown()
        {
            // 20 ms frames (~50 FPS at a 60 target) pinned at the scale
            // floor for a full minute: render scale absorbs it, the
            // tier must not drop.
            var policy = new DynamicResolutionPolicy(60, .9f, .6f, .9f);
            var action = Run(policy, 20f, 60f);
            Assert.That(action, Is.Not.EqualTo(DynamicResolutionAction.StepTierDown));
            Assert.That(policy.CurrentScale, Is.EqualTo(.6f).Within(.001f));
        }

        [Test]
        public void SevereSustainedMissStepsDownOnlyAfterGraceAndWindow()
        {
            var policy = new DynamicResolutionPolicy(60, .9f, .6f, .9f);
            policy.ResetForTier(.9f); // starts the post-load grace
            // 30 ms frames: scale reaches the floor during grace, but
            // no tier step may fire inside grace + sustained window.
            var early = Run(policy, 30f,
                DynamicResolutionPolicy.TierStepGraceSeconds + 4f);
            Assert.That(early, Is.Not.EqualTo(DynamicResolutionAction.StepTierDown));
            var later = Run(policy, 30f,
                DynamicResolutionPolicy.TierStepDownAfterSeconds + 2f);
            Assert.That(later, Is.EqualTo(DynamicResolutionAction.StepTierDown));
        }

        [Test]
        public void BriefSevereStretchDoesNotStepDown()
        {
            var policy = new DynamicResolutionPolicy(60, .9f, .6f, .9f);
            Run(policy, 16f, 2f);          // healthy
            var action = Run(policy, 30f, 5f); // one heavy stretch
            Assert.That(action, Is.Not.EqualTo(DynamicResolutionAction.StepTierDown));
            Run(policy, 16f, 5f);          // recovers, timers reset
            action = Run(policy, 30f, 5f); // another, still not sustained
            Assert.That(action, Is.Not.EqualTo(DynamicResolutionAction.StepTierDown));
        }
    }
}
