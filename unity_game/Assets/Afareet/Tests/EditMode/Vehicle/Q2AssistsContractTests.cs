using System.Collections.Generic;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    /// <summary>Q2-HANDLING-001: assists toggleable + persisted, traction
    /// levels, auto-accelerate, sensitivity persistence, data-driven
    /// tuning (NFS §3). Policy is pure; persistence tests back up and
    /// restore the real PlayerPrefs keys.</summary>
    public sealed class Q2AssistsContractTests
    {
        private static readonly string[] AssistKeys =
        {
            HandlingActivation.SteeringAssistPlayerPrefsKey,
            HandlingActivation.BrakeAssistPlayerPrefsKey,
            HandlingActivation.TractionControlPlayerPrefsKey,
            HandlingActivation.AutoAcceleratePlayerPrefsKey,
            HandlingActivation.SteeringSensitivityPlayerPrefsKey,
            HandlingActivation.PedalSensitivityPlayerPrefsKey
        };

        private readonly Dictionary<string, (bool exists, int intValue, float floatValue)> backup = new();

        [SetUp]
        public void BackUpPrefs()
        {
            backup.Clear();
            foreach (var key in AssistKeys)
            {
                backup[key] = (PlayerPrefs.HasKey(key), PlayerPrefs.GetInt(key, 0), PlayerPrefs.GetFloat(key, 0f));
                PlayerPrefs.DeleteKey(key);
            }
            PlayerPrefs.Save();
        }

        [TearDown]
        public void RestorePrefs()
        {
            foreach (var key in AssistKeys)
            {
                PlayerPrefs.DeleteKey(key);
                if (!backup.TryGetValue(key, out var saved) || !saved.exists)
                    continue;
                if (key.Contains("sensitivity"))
                    PlayerPrefs.SetFloat(key, saved.floatValue);
                else
                    PlayerPrefs.SetInt(key, saved.intValue);
            }
            PlayerPrefs.Save();
        }

        private static DriverAssistsTuning Tuning() =>
            new(0.35f, 6f, 0.25f, 6f, 0.30f, 0.55f, 0.80f, 0.85f);

        private static DriverAssistsSettings Settings(
            bool steering = true, bool brake = true,
            TractionControlLevel traction = TractionControlLevel.Medium,
            bool autoAccelerate = false, float steeringSensitivity = 1f,
            float pedalSensitivity = 1f) =>
            new(steering, brake, traction, autoAccelerate, steeringSensitivity, pedalSensitivity);

        [Test]
        public void DefaultsAreAssistsOnMediumTractionAutoAccelerateOff()
        {
            var settings = HandlingActivation.AssistsSettings;
            Assert.That(settings.SteeringAssistEnabled, Is.True);
            Assert.That(settings.BrakeAssistEnabled, Is.True);
            Assert.That(settings.TractionControl, Is.EqualTo(TractionControlLevel.Medium));
            Assert.That(settings.AutoAccelerateEnabled, Is.False);
            Assert.That(settings.SteeringSensitivity, Is.EqualTo(1f));
            Assert.That(settings.PedalSensitivity, Is.EqualTo(1f));
        }

        [Test]
        public void AssistsRoundTripThroughPlayerPrefs()
        {
            HandlingActivation.SetAssistsSettings(Settings(
                steering: false, brake: false, traction: TractionControlLevel.High,
                autoAccelerate: true, steeringSensitivity: 1.25f, pedalSensitivity: 0.75f));

            var loaded = HandlingActivation.AssistsSettings;
            Assert.That(loaded.SteeringAssistEnabled, Is.False);
            Assert.That(loaded.BrakeAssistEnabled, Is.False);
            Assert.That(loaded.TractionControl, Is.EqualTo(TractionControlLevel.High));
            Assert.That(loaded.AutoAccelerateEnabled, Is.True);
            Assert.That(loaded.SteeringSensitivity, Is.EqualTo(1.25f).Within(0.0001f));
            Assert.That(loaded.PedalSensitivity, Is.EqualTo(0.75f).Within(0.0001f));
        }

        [Test]
        public void IndividualSettersPersistWithoutClobberingOthers()
        {
            HandlingActivation.SetTractionControlLevel(TractionControlLevel.Off);
            HandlingActivation.SetSteeringSensitivity(1.4f);
            HandlingActivation.SetAutoAccelerateEnabled(true);

            var loaded = HandlingActivation.AssistsSettings;
            Assert.That(loaded.TractionControl, Is.EqualTo(TractionControlLevel.Off));
            Assert.That(loaded.SteeringSensitivity, Is.EqualTo(1.4f).Within(0.0001f));
            Assert.That(loaded.AutoAccelerateEnabled, Is.True);
            Assert.That(loaded.SteeringAssistEnabled, Is.True);
            Assert.That(loaded.PedalSensitivity, Is.EqualTo(1f));
        }

        [Test]
        public void CorruptStoredValuesFallBackSafely()
        {
            PlayerPrefs.SetInt(HandlingActivation.TractionControlPlayerPrefsKey, 99);
            PlayerPrefs.SetFloat(HandlingActivation.SteeringSensitivityPlayerPrefsKey, 42f);
            PlayerPrefs.SetFloat(HandlingActivation.PedalSensitivityPlayerPrefsKey, float.NaN);
            PlayerPrefs.Save();

            var loaded = HandlingActivation.AssistsSettings;
            Assert.That(loaded.TractionControl, Is.EqualTo(TractionControlLevel.Medium));
            Assert.That(loaded.SteeringSensitivity, Is.EqualTo(VehicleHandlingPolicy.MaxSensitivity));
            Assert.That(loaded.PedalSensitivity, Is.EqualTo(VehicleHandlingPolicy.DefaultSensitivity));
        }

        [Test]
        public void TractionLevelsScaleDriveLimitAndOffIsPassThrough()
        {
            var tuning = Tuning();
            Assert.That(VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.Off, tuning), Is.EqualTo(0f));
            Assert.That(VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.Low, tuning),
                Is.LessThan(VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.Medium, tuning)));
            Assert.That(VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.High, tuning),
                Is.GreaterThan(VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.Medium, tuning)));

            var offStrength = VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.Off, tuning);
            Assert.That(VehicleHandlingPolicy.LimitDriveForTraction(1f, 12f, 3.5f, offStrength), Is.EqualTo(1f));
            var highStrength = VehicleHandlingPolicy.TractionStrengthForLevel(TractionControlLevel.High, tuning);
            Assert.That(VehicleHandlingPolicy.LimitDriveForTraction(1f, 12f, 3.5f, highStrength),
                Is.EqualTo(0.2f).Within(0.0001f));
        }

        [Test]
        public void SteeringAssistDampsOnlyWithSlipAndNeverReverses()
        {
            var tuning = Tuning();
            Assert.That(VehicleHandlingPolicy.ConditionSteerInput(1f, 0f, Settings(), tuning), Is.EqualTo(1f));
            Assert.That(VehicleHandlingPolicy.ConditionSteerInput(1f, 6f, Settings(), tuning),
                Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ConditionSteerInput(-1f, 60f, Settings(), tuning),
                Is.EqualTo(-0.65f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ConditionSteerInput(1f, 6f, Settings(steering: false), tuning),
                Is.EqualTo(1f));
        }

        [Test]
        public void SensitivityScalesAnalogInputAndClamps()
        {
            Assert.That(VehicleHandlingPolicy.ApplySensitivity(0.5f, 1.5f), Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ApplySensitivity(1f, 1.5f), Is.EqualTo(1f));
            Assert.That(VehicleHandlingPolicy.ApplySensitivity(0.5f, 0.5f), Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ApplySensitivity(float.NaN, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void BrakeAssistBoostsAtLowSlipAndFadesWithSlip()
        {
            var tuning = Tuning();
            Assert.That(VehicleHandlingPolicy.EffectiveBrakeDeceleration(34f, 0f, Settings(), tuning),
                Is.EqualTo(42.5f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.EffectiveBrakeDeceleration(34f, 6f, Settings(), tuning),
                Is.EqualTo(34f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.EffectiveBrakeDeceleration(34f, 0f, Settings(brake: false), tuning),
                Is.EqualTo(34f));
        }

        [Test]
        public void AutoAccelerateHoldsThrottleButBrakeAndReverseWin()
        {
            var tuning = Tuning();
            var auto = Settings(autoAccelerate: true);
            Assert.That(VehicleHandlingPolicy.ResolveThrottleInput(0f, false, auto, tuning),
                Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ResolveThrottleInput(1f, false, auto, tuning), Is.EqualTo(1f));
            Assert.That(VehicleHandlingPolicy.ResolveThrottleInput(0f, true, auto, tuning), Is.EqualTo(0f));
            Assert.That(VehicleHandlingPolicy.ResolveThrottleInput(-0.6f, false, auto, tuning),
                Is.EqualTo(-0.6f).Within(0.0001f));
            Assert.That(VehicleHandlingPolicy.ResolveThrottleInput(0f, false, Settings(), tuning), Is.EqualTo(0f));
        }

        [Test]
        public void ConfigAssistsTuningIsDataDrivenAndValidated()
        {
            var config = ScriptableObject.CreateInstance<ArcadeCarConfig>();
            try
            {
                Assert.That(config.IsValid(out var error), Is.True, error);
                Assert.That(config.AssistsTuning.TractionStrengthMedium, Is.EqualTo(config.tractionStrength));
                Assert.That(config.AssistsTuning.TractionStrengthLow,
                    Is.LessThanOrEqualTo(config.AssistsTuning.TractionStrengthMedium));
                Assert.That(config.AssistsTuning.TractionStrengthHigh,
                    Is.GreaterThanOrEqualTo(config.AssistsTuning.TractionStrengthMedium));

                config.tractionStrengthLow = 0.9f;
                Assert.That(config.IsValid(out var orderError), Is.False);
                StringAssert.Contains("assists", orderError);

                config.tractionStrengthLow = 0.3f;
                config.steeringAssistStrength = float.NaN;
                Assert.That(config.IsValid(out var nanError), Is.False);
                StringAssert.Contains("assists", nanError);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }
    }
}
