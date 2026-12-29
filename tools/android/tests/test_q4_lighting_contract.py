import json
import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
POLICY = 'unity_game/Assets/Afareet/Scripts/Rendering/CairoNightLightingPolicy.cs'
PASS = 'unity_game/Assets/Afareet/Scripts/Rendering/CairoNightLightingPass.cs'
STAGE_PROFILE = ('unity_game/Assets/Afareet/Scripts/Rendering/'
                 'AdvancedGraphics/StageGraphicsProfile.cs')
ADV_POLICY = ('unity_game/Assets/Afareet/Scripts/Rendering/'
              'AdvancedGraphics/AdvancedGraphicsPolicy.cs')
TIER_CONFIG = 'unity_game/Assets/Afareet/Resources/Config/runtime_builtin_quality_tiers.json'
ENV_POLICY = 'unity_game/Assets/Afareet/Scripts/World/Environment/EnvironmentDetailPolicy.cs'


def luminance(r, g, b):
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


class Q4LightingContractTests(unittest.TestCase):
    """Q4-GRAPHICS-001: navy/gold/cyan-magenta hero lighting, fog matched
    to horizon, one hierarchy owner, corridor cascades, honest budgets.
    Static contract only; Q4 PASS needs owner-judged device video."""

    def _read(self, path):
        return (REPO_ROOT / path).read_text(encoding='utf-8')

    def test_fog_is_horizon_and_palette_is_cinematic(self):
        text = self._read(POLICY)
        horizon = re.search(
            r'HorizonR = ([\d.]+)f, HorizonG = ([\d.]+)f, HorizonB = ([\d.]+)f', text)
        self.assertIsNotNone(horizon)
        hr, hg, hb = (float(v) for v in horizon.groups())
        # Navy: blue-dominant, dark, readable above black.
        self.assertGreater(hb, hr)
        self.assertGreater(hr, hg)
        self.assertLess(luminance(hr, hg, hb), 0.20)
        self.assertGreater(luminance(hr, hg, hb), 0.08)
        fog = re.search(r'fogR: ([\d.]+)f, fogG: ([\d.]+)f, fogB: ([\d.]+)f', text)
        self.assertEqual((hr, hg, hb), tuple(float(v) for v in fog.groups()),
                         'fog must equal the horizon band')
        # Horizon mirror matches the World sky-dome CairoNight band.
        env = self._read(ENV_POLICY)
        self.assertIn('new Color(0.16f, 0.10f, 0.30f)', env)
        for token in ('GoldPracticalR = 1.0f', 'NeonCyanB = 1.0f',
                      'NeonMagentaR = 1.0f', 'PaletteIsCinematic'):
            self.assertIn(token, text)

    def test_one_hierarchy_owner_and_stage_hook(self):
        policy = self._read(POLICY)
        self.assertIn('OwnsHierarchyFor', policy)
        for stage in ('"downtown"', '"nile_corniche"', '"giza"'):
            self.assertIn(stage, policy)
        pass_text = self._read(PASS)
        self.assertIn('public static void SetStageId', pass_text)
        self.assertIn('OwnsHierarchyFor(stageId)', pass_text)
        profile = self._read(STAGE_PROFILE)
        self.assertIn('LightingForStage', profile)
        self.assertIn('StageOwnsAtmosphere', profile)

    def test_shadow_corridor_matches_tier_config_cascades(self):
        config = json.loads(self._read(TIER_CONFIG))
        tiers = [config[k] for k in ('low', 'mid', 'high', 'ultra')]
        self.assertEqual([0, 2, 4, 4], [t['shadowCascades'] for t in tiers])
        self.assertEqual([2, 4, 6, 8], [t['pixelLightCount'] for t in tiers])
        policy = self._read(POLICY)
        corridors = re.findall(
            r'new ShadowCorridor\((\d+), ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, '
            r'([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, (true|false)\)', policy)
        self.assertEqual(4, len(corridors))
        self.assertEqual([0, 2, 4, 4], [int(c[0]) for c in corridors])
        self.assertEqual('false', corridors[0][8], 'Low must not claim soft shadows')
        for c in corridors[2:]:
            x, y, z = float(c[2]), float(c[3]), float(c[4])
            self.assertLess(0, x)
            self.assertLess(x, y)
            self.assertLess(y, z)
            self.assertLess(z, 1)
        pass_text = self._read(PASS)
        for token in ('shadowCascade2Split', 'shadowCascade4Split',
                      'shadowNearPlaneOffset'):
            self.assertIn(token, pass_text)
        # Controller owns distance/cascades/resolution; pass must not fight it.
        self.assertNotIn('QualitySettings.shadowDistance =', pass_text)
        self.assertNotIn('QualitySettings.shadowCascades =', pass_text)

    def test_practical_probe_volumetric_budgets_tier_honest(self):
        policy = self._read(POLICY)
        budgets = re.findall(
            r'new PracticalLightBudget\(maxEnabled: (\d+), maxPixel: (\d+), '
            r'cullDistanceMeters: ([\d.]+)f\)', policy)
        self.assertEqual(4, len(budgets), 'Low/Mid/High/Ultra budgets')
        self.assertEqual([2, 4, 6, 8], [int(b[1]) for b in budgets])
        enabled = [int(b[0]) for b in budgets]
        self.assertEqual(sorted(enabled), enabled)
        self.assertIn('VertexLightsEvaluatedPerObject = 4', policy)
        adv = self._read(ADV_POLICY)
        cones = [int(v) for v in re.findall(
            r'true, (\d+), (?:0\.5f|0\.75f|1\.0f),', adv)]
        self.assertEqual([12, 16, 20], cones)
        for cone_cap, enabled_cap in zip(cones, enabled[1:]):
            self.assertLessEqual(cone_cap, enabled_cap,
                                 'cones only spawn on enabled lights')
        pass_text = self._read(PASS)
        self.assertIn('DefaultReflectionMode.Custom', pass_text)
        self.assertIn('customReflectionTexture', pass_text)
        self.assertIn('SelectEnabledInto', pass_text)
        self.assertNotIn('new HashSet', pass_text,
                         '2 Hz budgeting must not allocate')
        self.assertNotIn('.IndexOf(', pass_text)

    def test_contact_shadow_tier_alpha_and_slope_alignment(self):
        policy = self._read(POLICY)
        self.assertIn('ContactShadowAlphaScaleFor', policy)
        pass_text = self._read(PASS)
        self.assertIn('ContactShadowAlphaScaleFor', pass_text)
        self.assertIn('groundNormal', pass_text)
        self.assertIn('FromToRotation(Vector3.up, groundNormal)', pass_text)
        self.assertIn('verified=false', pass_text)


if __name__ == '__main__':
    unittest.main()
