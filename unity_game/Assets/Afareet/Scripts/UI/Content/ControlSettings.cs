using UnityEngine;

namespace Afareet.UI.Content
{
    public enum SteeringMode
    {
        /// <summary>Tilt steering + touch override (opt-in).</summary>
        Hybrid = 0,
        /// <summary>Touch buttons only; gyro steering is ignored.
        /// The shipped default: tilt calibration captured at the START
        /// tap made the car pull to one side and auto-cruise drove it
        /// with no input (playtest defect), so motion driving is now
        /// something the player turns on, not something to escape.</summary>
        TouchOnly = 1,
        /// <summary>Tilt steering only; steer buttons hidden/ignored.</summary>
        TiltOnly = 2
    }

    /// <summary>
    /// Persisted control preferences bound by the settings screen and read
    /// by PrototypeHud each frame (merge point: three small hunks there).
    /// Defaults: TouchOnly buttons, sensitivity 1.0, steering buttons
    /// shown, auto-accelerate OFF (no motion without input).
    /// </summary>
    public static class ControlSettings
    {
        public const string ModeKey = "afareet.controls.steering_mode";
        public const string TouchSensitivityKey = "afareet.controls.touch_sensitivity";
        public const string TiltSensitivityKey = "afareet.controls.tilt_sensitivity";
        public const string SteeringButtonsKey = "afareet.controls.steering_buttons";
        public const string AutoAccelerateKey = "afareet.controls.auto_accelerate";

        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 1.5f;

        private static bool loaded;
        private static SteeringMode mode = SteeringMode.TouchOnly;
        private static float touchSensitivity = 1f;
        private static float tiltSensitivity = 1f;
        private static bool steeringButtons = true;
        private static bool autoAccelerate;

        public static SteeringMode Mode { get { EnsureLoaded(); return mode; } }
        public static float TouchSensitivity { get { EnsureLoaded(); return touchSensitivity; } }
        public static float TiltSensitivity { get { EnsureLoaded(); return tiltSensitivity; } }
        public static bool SteeringButtons { get { EnsureLoaded(); return steeringButtons; } }

        /// <summary>Hands-free cruise throttle. Default OFF: the car
        /// must not move until the player presses GO.</summary>
        public static bool AutoAccelerate { get { EnsureLoaded(); return autoAccelerate; } }

        /// <summary>Gyro steering may drive the car in this mode.</summary>
        public static bool TiltSteeringAllowed => Mode != SteeringMode.TouchOnly;

        /// <summary>
        /// On-screen steer buttons are drawn and honoured. TiltOnly hides
        /// them even if the toggle is on, so the mode is never a dead
        /// control; GO/DRIFT/SPIRIT/BRAKE always remain.
        /// </summary>
        public static bool SteeringButtonsVisible =>
            SteeringButtons && Mode != SteeringMode.TiltOnly;

        public static void SetMode(SteeringMode value)
        {
            EnsureLoaded();
            mode = value;
            PlayerPrefs.SetInt(ModeKey, (int)value);
            PlayerPrefs.Save();
        }

        public static void SetTouchSensitivity(float value)
        {
            EnsureLoaded();
            touchSensitivity = ClampSensitivity(value, touchSensitivity);
            PlayerPrefs.SetFloat(TouchSensitivityKey, touchSensitivity);
            PlayerPrefs.Save();
        }

        public static void SetTiltSensitivity(float value)
        {
            EnsureLoaded();
            tiltSensitivity = ClampSensitivity(value, tiltSensitivity);
            PlayerPrefs.SetFloat(TiltSensitivityKey, tiltSensitivity);
            PlayerPrefs.Save();
        }

        public static void SetSteeringButtons(bool value)
        {
            EnsureLoaded();
            steeringButtons = value;
            PlayerPrefs.SetInt(SteeringButtonsKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetAutoAccelerate(bool value)
        {
            EnsureLoaded();
            autoAccelerate = value;
            PlayerPrefs.SetInt(AutoAccelerateKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Scale a -1..1 steer value; result stays in -1..1.</summary>
        public static float ApplySensitivity(float steer, float sensitivity)
        {
            if (float.IsNaN(steer))
                return 0f;
            var scale = ClampSensitivity(sensitivity, 1f);
            return Mathf.Clamp(steer * scale, -1f, 1f);
        }

        public static float ClampSensitivity(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return Mathf.Clamp(fallback, MinSensitivity, MaxSensitivity);
            return Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        }

        /// <summary>Re-read persisted values (tests / settings reset).</summary>
        public static void Reload()
        {
            loaded = false;
            EnsureLoaded();
        }

        private static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            var storedMode = PlayerPrefs.GetInt(ModeKey, (int)SteeringMode.TouchOnly);
            mode = storedMode >= 0 && storedMode <= 2
                ? (SteeringMode)storedMode
                : SteeringMode.TouchOnly;
            touchSensitivity = ClampSensitivity(
                PlayerPrefs.GetFloat(TouchSensitivityKey, 1f), 1f);
            tiltSensitivity = ClampSensitivity(
                PlayerPrefs.GetFloat(TiltSensitivityKey, 1f), 1f);
            steeringButtons = PlayerPrefs.GetInt(SteeringButtonsKey, 1) == 1;
            autoAccelerate = PlayerPrefs.GetInt(AutoAccelerateKey, 0) == 1;
        }
    }
}
