using UnityEngine;

namespace Afareet.Vehicle.Handling
{
    /// <summary>Player handling-authority preference, persisted driver
    /// assists (Q2, NFS §3), and equipped-vehicle tuning selection.
    /// Authority defaults on; pause toggle persists it. Assists default
    /// to <see cref="DriverAssistsSettings.Default"/> and every setter
    /// saves immediately, mirroring the authority toggle.</summary>
    public static class HandlingActivation
    {
        public const string AuthorityPlayerPrefsKey = "afareet.handling.authority.v1";
        public const string SteeringAssistPlayerPrefsKey = "afareet.assists.steering.v1";
        public const string BrakeAssistPlayerPrefsKey = "afareet.assists.brake.v1";
        public const string TractionControlPlayerPrefsKey = "afareet.assists.traction.v1";
        public const string AutoAcceleratePlayerPrefsKey = "afareet.assists.auto_accelerate.v1";
        public const string SteeringSensitivityPlayerPrefsKey = "afareet.assists.steering_sensitivity.v1";
        public const string PedalSensitivityPlayerPrefsKey = "afareet.assists.pedal_sensitivity.v1";

        public static bool AuthorityEnabled =>
            PlayerPrefs.GetInt(AuthorityPlayerPrefsKey, 1) == 1;
        public static void SetAuthorityEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(AuthorityPlayerPrefsKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Reads all persisted assists, sanitized: corrupt or
        /// out-of-range stored values fall back per
        /// VehicleHandlingPolicy.NormalizeAssists instead of breaking
        /// input. Absent keys yield DriverAssistsSettings.Default.</summary>
        public static DriverAssistsSettings AssistsSettings
        {
            get
            {
                var defaults = DriverAssistsSettings.Default;
                return VehicleHandlingPolicy.NormalizeAssists(new DriverAssistsSettings(
                    PlayerPrefs.GetInt(SteeringAssistPlayerPrefsKey, defaults.SteeringAssistEnabled ? 1 : 0) == 1,
                    PlayerPrefs.GetInt(BrakeAssistPlayerPrefsKey, defaults.BrakeAssistEnabled ? 1 : 0) == 1,
                    (TractionControlLevel)PlayerPrefs.GetInt(
                        TractionControlPlayerPrefsKey, (int)defaults.TractionControl),
                    PlayerPrefs.GetInt(AutoAcceleratePlayerPrefsKey, defaults.AutoAccelerateEnabled ? 1 : 0) == 1,
                    PlayerPrefs.GetFloat(SteeringSensitivityPlayerPrefsKey, defaults.SteeringSensitivity),
                    PlayerPrefs.GetFloat(PedalSensitivityPlayerPrefsKey, defaults.PedalSensitivity)));
            }
        }

        /// <summary>Persists the whole assists set with one Save, for
        /// settings screens that apply several toggles/sliders at once.
        /// Values are normalized before storage.</summary>
        public static void SetAssistsSettings(DriverAssistsSettings settings)
        {
            var normalized = VehicleHandlingPolicy.NormalizeAssists(settings);
            PlayerPrefs.SetInt(SteeringAssistPlayerPrefsKey, normalized.SteeringAssistEnabled ? 1 : 0);
            PlayerPrefs.SetInt(BrakeAssistPlayerPrefsKey, normalized.BrakeAssistEnabled ? 1 : 0);
            PlayerPrefs.SetInt(TractionControlPlayerPrefsKey, (int)normalized.TractionControl);
            PlayerPrefs.SetInt(AutoAcceleratePlayerPrefsKey, normalized.AutoAccelerateEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(SteeringSensitivityPlayerPrefsKey, normalized.SteeringSensitivity);
            PlayerPrefs.SetFloat(PedalSensitivityPlayerPrefsKey, normalized.PedalSensitivity);
            PlayerPrefs.Save();
        }

        public static void SetSteeringAssistEnabled(bool enabled) =>
            SetAssistsSettings(With(steeringAssistEnabled: enabled));

        public static void SetBrakeAssistEnabled(bool enabled) =>
            SetAssistsSettings(With(brakeAssistEnabled: enabled));

        public static void SetTractionControlLevel(TractionControlLevel level) =>
            SetAssistsSettings(With(tractionControl: level));

        public static void SetAutoAccelerateEnabled(bool enabled) =>
            SetAssistsSettings(With(autoAccelerateEnabled: enabled));

        public static void SetSteeringSensitivity(float sensitivity) =>
            SetAssistsSettings(With(steeringSensitivity: sensitivity));

        public static void SetPedalSensitivity(float sensitivity) =>
            SetAssistsSettings(With(pedalSensitivity: sensitivity));

        private static DriverAssistsSettings With(
            bool? steeringAssistEnabled = null,
            bool? brakeAssistEnabled = null,
            TractionControlLevel? tractionControl = null,
            bool? autoAccelerateEnabled = null,
            float? steeringSensitivity = null,
            float? pedalSensitivity = null)
        {
            var current = AssistsSettings;
            return new DriverAssistsSettings(
                steeringAssistEnabled ?? current.SteeringAssistEnabled,
                brakeAssistEnabled ?? current.BrakeAssistEnabled,
                tractionControl ?? current.TractionControl,
                autoAccelerateEnabled ?? current.AutoAccelerateEnabled,
                steeringSensitivity ?? current.SteeringSensitivity,
                pedalSensitivity ?? current.PedalSensitivity);
        }

        public static CarClassTuningProfile ProfileForEquippedVehicle(string equippedVehicleId)
        {
            // Catalog: hero_starter is balanced Street; boss unlock
            // djinn_spirit is the Super-class spirit car. Unknown ids use
            // starter tuning rather than failing spawn.
            return CarClassTuningProfile.ForClass(
                equippedVehicleId == "djinn_spirit" ? CarClass.Super : CarClass.Street);
        }
    }
}
