using System;
using Afareet.Rendering;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class QualityTierPolicyTests
    {
        private static MobileRenderSelection Selection() => new()
        {
            lowBelowSystemMemoryMb = 4096,
            highAtOrAboveSystemMemoryMb = 6144,
            lowBelowGraphicsMemoryMb = 1024,
            highAtOrAboveGraphicsMemoryMb = 2048,
            lowBelowShaderLevel = 35,
            highAtOrAboveShaderLevel = 45,
            ultraAtOrAboveSystemMemoryMb = 8192
        };

        [TestCase("Adreno (TM) 710", MobileRenderTier.High)]   // design target
        [TestCase("Adreno (TM) 720", MobileRenderTier.High)]
        [TestCase("Adreno (TM) 740", MobileRenderTier.Ultra)]
        [TestCase("Adreno (TM) 660", MobileRenderTier.High)]
        [TestCase("Adreno (TM) 619", MobileRenderTier.Mid)]
        [TestCase("Adreno (TM) 506", MobileRenderTier.Low)]
        [TestCase("Mali-G57 MC2", MobileRenderTier.Mid)]
        [TestCase("Mali-G78 MP14", MobileRenderTier.High)]
        [TestCase("Mali-G710 MC10", MobileRenderTier.Ultra)]
        [TestCase("Immortalis-G715", MobileRenderTier.Ultra)]
        public void GpuClassDrivesTier(string gpu, MobileRenderTier expected)
        {
            Assert.That(DeviceTierPolicy.Classify(Selection(), gpu, 8192, 4096, 50),
                Is.EqualTo(expected));
        }

        [Test]
        public void LowRamCapsUltraAndHigh()
        {
            // Flagship GPU, 6 GB RAM: Ultra -> High. 4 GB: -> Mid.
            Assert.That(DeviceTierPolicy.Classify(Selection(), "Adreno (TM) 740", 6144, 4096, 50),
                Is.EqualTo(MobileRenderTier.High));
            Assert.That(DeviceTierPolicy.Classify(Selection(), "Adreno (TM) 740", 4096, 4096, 50),
                Is.EqualTo(MobileRenderTier.Mid));
        }

        [Test]
        public void HardFloorsForceLowRegardlessOfGpu()
        {
            Assert.That(DeviceTierPolicy.Classify(Selection(), "Adreno (TM) 740", 3072, 4096, 50),
                Is.EqualTo(MobileRenderTier.Low));
            Assert.That(DeviceTierPolicy.Classify(Selection(), "Adreno (TM) 740", 8192, 4096, 30),
                Is.EqualTo(MobileRenderTier.Low));
        }

        [Test]
        public void UnknownGpuFallsBackToMemoryThresholds()
        {
            Assert.That(DeviceTierPolicy.Classify(Selection(), "SomeFutureGPU", 8192, 4096, 50),
                Is.EqualTo(MobileRenderTier.High));
            Assert.That(DeviceTierPolicy.Classify(Selection(), null, 0, 0, 0),
                Is.EqualTo(MobileRenderTier.Mid));
        }

        [TestCase("ultra", MobileRenderTier.Ultra)]
        [TestCase("ULTRA", MobileRenderTier.Ultra)]
        public void UltraOverrideParses(string value, MobileRenderTier expected)
        {
            Assert.That(MobileRenderQualityPolicy.TryParseOverride(value, out var tier), Is.True);
            Assert.That(tier, Is.EqualTo(expected));
        }

        [Test]
        public void LabelsExistInArabicAndEnglish()
        {
            foreach (MobileRenderTier tier in Enum.GetValues(typeof(MobileRenderTier)))
            {
                Assert.That(QualityLabels.TierName(tier, arabic: true), Is.Not.Empty);
                Assert.That(QualityLabels.TierName(tier, arabic: false), Is.Not.Empty);
            }
            Assert.That(QualityLabels.TierName(MobileRenderTier.Mid, arabic: false), Is.EqualTo("Medium"));
        }

        [Test]
        public void SchemaV2ConfigValidatesAndNonMonotonicBudgetIsRejected()
        {
            var config = ValidV2Config();
            Assert.DoesNotThrow(() => MobileRenderQualityPolicy.ValidateConfig(config));
            config.ultra.maxTrafficVehicles = 1; // below high
            Assert.Throws<InvalidOperationException>(
                () => MobileRenderQualityPolicy.ValidateConfig(config));
        }

        [Test]
        public void SchemaV2RequiresUltraProfile()
        {
            var config = ValidV2Config();
            config.ultra = null;
            Assert.Throws<InvalidOperationException>(
                () => MobileRenderQualityPolicy.ValidateConfig(config));
        }

        private static MobileRenderQualityConfig ValidV2Config() => new()
        {
            schemaVersion = 2,
            selection = Selection(),
            low = Profile(30, .8f, .55f, 2, 8, 35f, 0, false, .45f, 8, 240f, .35f, 800, .75f),
            mid = Profile(60, .9f, .6f, 4, 12, 55f, 2, true, .7f, 14, 340f, .6f, 2000, 1f),
            high = Profile(60, 1f, .7f, 6, 16, 75f, 4, true, .9f, 20, 460f, .85f, 4000, 1.25f),
            ultra = Profile(60, 1f, .8f, 8, 24, 100f, 4, true, 1f, 26, 600f, 1f, 7000, 1.5f)
        };

        private static MobileRenderProfile Profile(
            int fps, float scale, float minScale, int pixelLights, int vertexLights,
            float shadowDistance, int cascades, bool post, float trafficScale,
            int maxTraffic, float envDistance, float particleScale, int maxParticles,
            float lodBias) => new()
        {
            targetFps = fps,
            renderScale = scale,
            minRenderScale = minScale,
            pixelLightCount = pixelLights,
            vertexLightBudget = vertexLights,
            shadowDistanceMeters = shadowDistance,
            softShadows = cascades > 0,
            shadowCascades = cascades,
            shadowResolution = cascades == 0 ? 0 : 2,
            antiAliasing = 2,
            anisotropicMode = 1,
            lodBias = lodBias,
            maximumLodLevel = 0,
            shaderMaximumLod = 300,
            softParticles = true,
            realtimeReflectionProbes = true,
            postProcessingEnabled = post,
            postResolutionScale = .5f,
            trafficDensityScale = trafficScale,
            maxTrafficVehicles = maxTraffic,
            envDetailDistanceMeters = envDistance,
            propCullDistanceMeters = envDistance * .5f,
            trafficCullDistanceMeters = envDistance * .65f,
            particleBudgetScale = particleScale,
            maxParticles = maxParticles
        };
    }
}
