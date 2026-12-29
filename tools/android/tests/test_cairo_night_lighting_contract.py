import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
POLICY = 'unity_game/Assets/Afareet/Scripts/Rendering/CairoNightLightingPolicy.cs'
PASS = 'unity_game/Assets/Afareet/Scripts/Rendering/CairoNightLightingPass.cs'
LIT_SHADER = 'unity_game/Assets/Afareet/Resources/AfareetLit.shader'
ATLAS_SHADER = 'unity_game/Assets/Afareet/Art/TracksEnvironments/CairoStreetKit/Shaders/S_Env_CairoStreetAtlas.shader'


def luminance(r, g, b):
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


class CairoNightLightingContractTests(unittest.TestCase):
    def _read(self, path):
        return (REPO_ROOT / path).read_text(encoding='utf-8')

    def test_lit_shaders_light_practicals_and_fog(self):
        for path in (LIT_SHADER, ATLAS_SHADER):
            text = self._read(path)
            self.assertIn('"LightMode"="ForwardBase"', text, path)
            self.assertIn('"LightMode"="ForwardAdd"', text, path)
            self.assertIn('multi_compile_fwdadd', text, path)
            self.assertIn('ShadeSH9', text, path)
            self.assertIn('UNITY_APPLY_FOG(', text, path)
            self.assertIn('UNITY_APPLY_FOG_COLOR', text, path)
            self.assertIn('UNITY_LIGHT_ATTENUATION', text, path)
            # The old flat diffuse floor must not return.
            self.assertNotIn('* .72 + .28', text, path)
            # Emission belongs to the base pass only (never added twice).
            # Base-pass-only emission: legacy direct add, or the AAA
            # emission-map variable defined once in ForwardBase.
            self.assertEqual(1, text.count('+ _EmissionColor.rgb') +
                             text.count('float3 emission = _EmissionColor.rgb'), path)

    def test_hierarchy_is_bright_medium_dark_ordered(self):
        text = self._read(POLICY)

        def rgb(name):
            match = re.search(
                rf'{name}R: ([\d.]+)f, {name}G: ([\d.]+)f, {name}B: ([\d.]+)f', text)
            self.assertIsNotNone(match, name)
            return luminance(*(float(v) for v in match.groups()))

        sky = rgb('ambientSky')
        equator = rgb('ambientEquator')
        ground = rgb('ambientGround')
        moon_match = re.search(
            r'moonR: ([\d.]+)f, moonG: ([\d.]+)f, moonB: ([\d.]+)f, moonIntensity: ([\d.]+)f', text)
        self.assertIsNotNone(moon_match)
        moon = luminance(*(float(v) for v in moon_match.groups()[:3])) * float(moon_match.group(4))
        # Authored lamp practicals run 3.4 intensity.
        self.assertGreater(3.4, moon)
        # Readability floors (first device video was pitch black):
        # equator fill and fog/sky glow must stay visibly above black.
        self.assertGreater(equator, 0.20)
        fog = rgb('fog')
        self.assertGreater(fog, 0.08)
        density = re.search(r'fogDensity: ([\d.]+)f', text)
        self.assertIsNotNone(density)
        self.assertLess(float(density.group(1)), 0.0035)
        self.assertGreater(moon, sky)
        self.assertGreater(sky, equator)
        self.assertGreater(equator, ground)
        self.assertGreater(ground, 0)

    def test_budgets_monotonic_and_within_pixel_light_tiers(self):
        text = self._read(POLICY)
        budgets = re.findall(
            r'new PracticalLightBudget\(maxEnabled: (\d+), maxPixel: (\d+), '
            r'cullDistanceMeters: ([\d.]+)f\)', text)
        self.assertEqual(4, len(budgets)) # Low/Mid/High/Ultra (Q4)
        enabled = [int(b[0]) for b in budgets]
        pixel = [int(b[1]) for b in budgets]
        cull = [float(b[2]) for b in budgets]
        self.assertEqual(sorted(enabled), enabled)
        self.assertEqual(sorted(pixel), pixel)
        self.assertEqual(sorted(cull), cull)
        # runtime_builtin_quality_tiers pixelLightCount is 2/4/6/8.
        self.assertEqual([2, 4, 6, 8], pixel)
        for cap_enabled, cap_pixel in zip(enabled, pixel):
            self.assertLessEqual(cap_pixel, cap_enabled)

    def test_pass_budgets_practicals_without_touching_vehicle_or_intensity(self):
        text = self._read(PASS)
        self.assertIn('AmbientMode.Trilight', text)
        self.assertIn('LightRenderMode.ForcePixel', text)
        self.assertIn('LightRenderMode.ForceVertex', text)
        self.assertIn('IsVehicleLight', text)
        self.assertIn('AFAREET_U3D_LGT002_NIGHT_LIGHTING_ACTIVE', text)
        self.assertIn('verified=false', text)
        # CairoAmbientPulse owns practical intensity; this pass must not fight it.
        self.assertNotIn('.intensity =', text.replace('moon.intensity =', ''))

    def test_contact_shadow_math_mirror(self):
        base_alpha, fade_height = 0.42, 2.5
        alpha = lambda h: base_alpha * (1 - min(1, max(0, h / fade_height)))
        self.assertAlmostEqual(0.42, alpha(0))
        self.assertLess(alpha(1), alpha(0))
        self.assertEqual(0, alpha(99))
        text = self._read(POLICY)
        self.assertIn('ContactShadowBaseAlpha = 0.42f', text)
        self.assertIn('ContactShadowFadeHeightMeters = 2.5f', text)


if __name__ == '__main__':
    unittest.main()
