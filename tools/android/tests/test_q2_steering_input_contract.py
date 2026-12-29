"""Q2-HANDLING-001: python mirror of the steering/input contract.

Mirrors DriveInputCurvePolicy + MobileDriveInputPolicy math (NFS doc
section 3) so the contract is checked without a Unity Editor, and pins
the source markers the runtime integration depends on.
"""
import math
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
VEHICLE = REPO / "unity_game/Assets/Afareet/Scripts/Vehicle"
DT = 1.0 / 60.0


def clamp(v, lo, hi):
    return lo if math.isnan(v) else max(lo, min(hi, v))


def clamp01(v):
    return clamp(v, 0.0, 1.0)


def smoothstep(t):
    x = clamp01(t)
    return x * x * (3 - 2 * x)


def sanitize_axis(v):
    return 0.0 if not math.isfinite(v) else clamp(v, -1.0, 1.0)


def sanitize_sens(v):
    return 1.0 if not math.isfinite(v) else clamp(v, 0.5, 1.5)


def slew(cur, target, attack, release, dt):
    winding = abs(target) > abs(cur) or (1 if target > 0 else -1 if target < 0 else 0) != (
        1 if cur > 0 else -1 if cur < 0 else 0)
    rate = attack if winding else release
    delta = clamp(target - cur, -rate * dt, rate * dt)
    return clamp(cur + delta, -1.0, 1.0)


def touch_steer(cur, direction, dt, sens=1.0):
    return slew(sanitize_axis(cur), sanitize_axis(direction) * 0.92,
                7.0 * sanitize_sens(sens), 10.0, dt)


def tilt_steer(cur, roll, offset, dt, sens=1.0):
    rel = (roll - offset) * sanitize_sens(sens)
    mag = abs(rel)
    if mag <= 2.5:
        target = 0.0
    else:
        norm = clamp01((mag - 2.5) / (24.0 - 2.5))
        target = norm ** 1.35 * (1 if rel > 0 else -1)
    cur = sanitize_axis(cur)
    unwinding = cur != 0 and (abs(target) < abs(cur) or
                              (target != 0 and (target > 0) != (cur > 0)))
    rate = 16.0 if unwinding else 9.0
    return cur + (target - cur) * (1 - math.exp(-rate * dt))


def gamepad_steer(x, sens=1.0):
    x = sanitize_axis(x)
    zoned = 0.0 if abs(x) <= 0.12 else clamp((abs(x) - 0.12) / 0.88, 0, 1) * (1 if x > 0 else -1)
    curved = abs(zoned) ** 1.5 * (1 if zoned > 0 else -1 if zoned < 0 else 0)
    return clamp(curved * sanitize_sens(sens), -1.0, 1.0)


def speed_scale(device, ratio):
    ratio = clamp01(ratio)
    top = {"gamepad": 0.72, "tilt": 0.80, "touch": 0.85, "keyboard": 0.85}[device]
    return 1.0 + (top - 1.0) * smoothstep(ratio)


class Q2SteeringInputContractTests(unittest.TestCase):
    def test_first_frame_responds_and_release_is_faster(self):
        wound = touch_steer(0.0, 1.0, DT)
        self.assertGreater(wound, 0.0)  # no dead frame
        self.assertGreater(0.92 - touch_steer(0.92, 0.0, DT), wound)
        tilt_wound = tilt_steer(0.0, 24.0, 0.0, DT)
        self.assertGreater(tilt_wound, 0.0)
        self.assertGreater(0.9 - tilt_steer(0.9, 0.0, 0.0, DT), tilt_wound)

    def test_sensitivity_scales_without_breaking_caps(self):
        self.assertGreater(touch_steer(0, 1, DT, 1.5), touch_steer(0, 1, DT, 0.5))
        steer = 0.0
        for _ in range(120):
            steer = touch_steer(steer, 1.0, DT, 1.5)
        self.assertAlmostEqual(steer, 0.92, places=6)
        self.assertGreater(tilt_steer(0, 12, 0, 1.0, 1.5), tilt_steer(0, 12, 0, 1.0, 0.5))
        self.assertGreater(gamepad_steer(0.6, 1.5), gamepad_steer(0.6, 0.5))
        self.assertEqual(gamepad_steer(1.0, 1.5), 1.0)
        self.assertEqual(gamepad_steer(0.05, 1.5), 0.0)
        self.assertEqual(sanitize_sens(float("nan")), 1.0)
        self.assertEqual(sanitize_sens(9.0), 1.5)

    def test_speed_sensitive_calms_all_devices_at_top_speed_only(self):
        for device in ("gamepad", "tilt", "touch", "keyboard"):
            self.assertEqual(speed_scale(device, 0.0), 1.0)
            top = speed_scale(device, 1.0)
            self.assertLess(top, 1.0)
            self.assertGreater(top, 0.5)
            mid = speed_scale(device, 0.5)
            self.assertLess(top, mid)
            self.assertLess(mid, 1.0)

    def test_non_finite_input_fails_safe_to_centre(self):
        self.assertEqual(gamepad_steer(float("nan")), 0.0)
        self.assertEqual(touch_steer(0.0, float("nan"), DT), 0.0)
        self.assertEqual(tilt_steer(0.0, float("nan"), 0.0, DT), 0.0)

    def test_source_contract_markers(self):
        curve = (VEHICLE / "Handling/DriveInputCurvePolicy.cs").read_text(encoding="utf-8")
        for marker in ("DriveInputSensitivity", "ApplySpeedSensitiveSteer",
                       "TiltReleaseSmoothingPerSecond", "DigitalHighSpeedSteerFactor",
                       "SanitizeAxis"):
            self.assertIn(marker, curve)
        mobile = (VEHICLE / "MobileDriveInputPolicy.cs").read_text(encoding="utf-8")
        for marker in ("SteeringWheelExpo", "TiltSteerReleaseSmoothingPerSecond",
                       "SanitizeSensitivity"):
            self.assertIn(marker, mobile)
        input_map = (VEHICLE / "ProductionInputMap.cs").read_text(encoding="utf-8")
        for binding in ("<Keyboard>/leftArrow", "<Keyboard>/rightArrow",
                        "<Keyboard>/upArrow", "<Keyboard>/downArrow",
                        "<Gamepad>/dpad/left", "<Gamepad>/dpad/right",
                        "<Gamepad>/leftStick/x"):
            self.assertIn(binding, input_map)


if __name__ == "__main__":
    unittest.main()
