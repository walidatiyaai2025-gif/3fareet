"""Q6-PERF-001: quality tiers actually switch, FPS/thermal/memory/hitch policy."""
import json
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
R = "unity_game/Assets/Afareet/Scripts/Rendering/"
CONFIG = ("unity_game/Assets/Afareet/Resources/Config/"
          "runtime_builtin_quality_tiers.json")


def read(p):
    return (ROOT / p).read_text(encoding="utf-8")


class Q6TierContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.cfg = json.loads(read(CONFIG))
        cls.tiers = [cls.cfg[k] for k in ("low", "mid", "high", "ultra")]

    def test_fps_policy_low30_mid_high_ultra60(self):
        self.assertEqual([t["targetFps"] for t in self.tiers], [30, 60, 60, 60])
        policy = read(R + "MobileRenderQualityPolicy.cs")
        self.assertIn("Low=30, Mid/High/Ultra=60", policy)
        # Override is a cap, never a raise above the Low floor tier.
        self.assertIn("public static int EffectiveFps", policy)
        self.assertIn("if (fpsOverride == 30) return 30;", policy)

    def test_every_claimed_axis_switches_monotonically(self):
        axes = ["shadowDistanceMeters", "shadowCascades", "shadowResolution",
                "pixelLightCount", "postResolutionScale", "particleBudgetScale",
                "maxParticles", "trafficDensityScale", "maxTrafficVehicles",
                "anisotropicMode", "shaderMaximumLod", "envDetailDistanceMeters",
                "propCullDistanceMeters", "trafficCullDistanceMeters"]
        for axis in axes:
            vals = [t[axis] for t in self.tiers]
            self.assertEqual(vals, sorted(vals), axis)
            self.assertLess(vals[0], vals[-1], f"{axis} never switches")
        for axis in ["softShadows", "softParticles", "realtimeReflectionProbes",
                     "postProcessingEnabled"]:
            vals = [t[axis] for t in self.tiers]
            self.assertEqual(vals, sorted(vals), axis)
            self.assertFalse(vals[0], axis)
            self.assertTrue(vals[-1], axis)

    def test_adjacent_tiers_differ_on_at_least_four_axes(self):
        keys = ["shadowDistanceMeters", "pixelLightCount", "postResolutionScale",
                "realtimeReflectionProbes", "particleBudgetScale",
                "trafficDensityScale", "anisotropicMode", "shaderMaximumLod",
                "renderScale", "minRenderScale", "postProcessingEnabled"]
        for a, b in zip(self.tiers, self.tiers[1:]):
            differing = sum(1 for k in keys if a[k] != b[k])
            self.assertGreaterEqual(differing, 4, (a, b))

    def test_textures_and_ceilings_are_code_owned_per_tier(self):
        contract = read(R + "QualityTierContract.cs")
        ceilings = [int(x) for x in re.findall(
            r"MobileRenderTier\.\w+ => (\d+),", contract)]
        self.assertEqual(ceilings, [1024, 1536, 2048, 2560])
        self.assertIn("tier == MobileRenderTier.Low ? 1 : 0", contract)
        controller = read(R + "MobileRenderQualityController.cs")
        self.assertIn("QualitySettings.globalTextureMipmapLimit", controller)
        self.assertIn("QualitySettings.realtimeReflectionProbes", controller)
        self.assertIn("Profiler.GetTotalReservedMemoryLong", controller)
        self.assertIn("getCurrentThermalStatus", controller)

    def test_hitch_guard_and_warmup(self):
        drs = read(R + "DynamicResolutionPolicy.cs")
        self.assertIn("HitchFrameMs = 50f", drs)
        self.assertIn("WarmupSeconds = 2.5f", drs)
        self.assertIn("HitchTierStepConsecutive = 3", drs)
        self.assertIn("IsWarmedUp && frameMs > HitchFrameMs", drs)

    def test_auto_detect_and_manual_persistence(self):
        device = read(R + "DeviceTierPolicy.cs")
        self.assertIn('"xclipse"', device)
        self.assertIn("model >= 940", device)
        # PowerVR/IMG is unknown -> fallback, not blanket Low.
        self.assertRegex(device, r'powervr.*return null', re.S)
        service = read(R + "QualitySettingsService.cs")
        self.assertIn("ModePlayerPrefsKey", service)
        self.assertIn("PlayerPrefs.Save()", service)
        controller = read(R + "MobileRenderQualityController.cs")
        # Manual tier honoured; guardrail sheds FPS, never rewrites prefs.
        self.assertIn('SetFrameRateCap30(true, "frame-guard")', controller)
        self.assertIn("Camera.allCamerasCount", controller)

    def test_bridge_exposes_ultra_beyond_int_tier(self):
        bridge = read("unity_game/Assets/Afareet/Scripts/Vehicle/QualityTierBridge.cs")
        for name in ["IsUltra", "PostResolutionScale", "ParticleCount",
                     "TrafficCount", "RealtimeReflections", "ScaledCount"]:
            self.assertIn(name, bridge)


if __name__ == "__main__":
    unittest.main()
