using Afareet.Rendering;
using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class GradePerfAutoTierTests
    {
        [Test]
        public void RamClassCorrectsReportedUsableMemory()
        {
            // 4 GB phone reports ~3.6 GB usable: must classify as 4 GB,
            // not hard-floor to Low (base config trap).
            Assert.That(AutoTierSuggestionPolicy.RamClassMb(3600), Is.EqualTo(4096));
            Assert.That(AutoTierSuggestionPolicy.RamClassMb(5700), Is.EqualTo(6144));
            Assert.That(AutoTierSuggestionPolicy.RamClassMb(7600), Is.EqualTo(8192));
            Assert.That(AutoTierSuggestionPolicy.RamClassMb(2700), Is.EqualTo(3072));
            Assert.That(AutoTierSuggestionPolicy.RamClassMb(0), Is.EqualTo(0));
        }

        [Test]
        public void CapableDevicesDoNotDefaultToLow()
        {
            // Design target: Adreno 710, 6 GB class (reports ~5700).
            var target = AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 710", 5700, 0, 35, 8);
            Assert.That(target.Tier, Is.EqualTo(MobileRenderTier.High));

            // 4 GB-class phone with a mid GPU: Mid, never Low-by-RAM-report.
            var fourGb = AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 619", 3600, 0, 35, 8);
            Assert.That(fourGb.Tier, Is.EqualTo(MobileRenderTier.Mid));

            // Unlisted Mali model (base policy returned Low outright).
            var mali = AutoTierSuggestionPolicy.Suggest(
                "Mali-G620", 5700, 0, 35, 8);
            Assert.That(mali.Tier, Is.EqualTo(MobileRenderTier.High));

            // Apple silicon (base policy: unknown -> Mid at best).
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Apple A17 Pro GPU", 7600, 0, 45, 6).Tier,
                Is.EqualTo(MobileRenderTier.Ultra));
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Apple A15 GPU", 5700, 0, 45, 6).Tier,
                Is.EqualTo(MobileRenderTier.High));

            // Unknown GPU on a capable device floors at Mid.
            var unknown = AutoTierSuggestionPolicy.Suggest(
                "SomeFutureGPU X1", 3600, 0, 35, 8);
            Assert.That(unknown.Tier, Is.GreaterThanOrEqualTo(MobileRenderTier.Mid));
        }

        [Test]
        public void WeakDevicesStillLandLow()
        {
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 605", 2700, 0, 35, 4).Tier,
                Is.EqualTo(MobileRenderTier.Low));
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Mali-G31", 2700, 0, 35, 4).Tier,
                Is.EqualTo(MobileRenderTier.Low));
            // Pre-GLES3 shader level is a hard floor.
            var old = AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 710", 7600, 0, 30, 8);
            Assert.That(old.Tier, Is.EqualTo(MobileRenderTier.Low));
            Assert.That(old.Reason, Is.EqualTo(AutoTierReason.ShaderTooOldLow));
            // Unknown GPU + 3 GB class = Low.
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "MysteryGPU", 2700, 0, 35, 4).Tier,
                Is.EqualTo(MobileRenderTier.Low));
        }

        [Test]
        public void RamCapsStrongGpuInLowRamPhone()
        {
            // Flagship GPU, 4 GB class: capped to Mid, reason logged.
            var capped = AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 740", 3600, 0, 45, 8);
            Assert.That(capped.Tier, Is.EqualTo(MobileRenderTier.Mid));
            Assert.That(capped.Reason, Is.EqualTo(AutoTierReason.GpuKnownRamCapped));
            // Same GPU, 8 GB class: Ultra.
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 740", 7600, 0, 45, 8).Tier,
                Is.EqualTo(MobileRenderTier.Ultra));
            // Unknown RAM never caps.
            Assert.That(AutoTierSuggestionPolicy.Suggest(
                "Adreno (TM) 740", 0, 0, 45, 8).Tier,
                Is.EqualTo(MobileRenderTier.Ultra));
        }

        [Test]
        public void LogLineCarriesDiagnosis()
        {
            var suggestion = AutoTierSuggestionPolicy.Suggest(
                "Mali-G620", 5700, 0, 35, 8);
            var line = suggestion.ToLogLine("Mali-G620", 5700, 35);
            Assert.That(line, Does.Contain("AFAREET_AUTO_TIER"));
            Assert.That(line, Does.Contain("tier=High"));
            Assert.That(line, Does.Contain("ramClassMb=6144"));
        }
    }
}
