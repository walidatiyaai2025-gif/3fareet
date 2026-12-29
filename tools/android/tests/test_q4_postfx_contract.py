import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
POLICY = 'unity_game/Assets/Afareet/Scripts/Vehicle/PostFxPolicy.cs'
PASS = 'unity_game/Assets/Afareet/Scripts/Vehicle/AfareetPostFxPass.cs'
SHADER = 'unity_game/Assets/Afareet/Resources/AfareetPostFx.shader'
ADV_PASS = ('unity_game/Assets/Afareet/Scripts/Rendering/'
            'AdvancedGraphics/AdvancedPostFxPass.cs')
PLANAR = ('unity_game/Assets/Afareet/Scripts/Rendering/'
          'AdvancedGraphics/PlanarReflectionPass.cs')
VOLUMETRIC = ('unity_game/Assets/Afareet/Scripts/Rendering/'
              'AdvancedGraphics/VolumetricLightPass.cs')
ADV_POLICY = ('unity_game/Assets/Afareet/Scripts/Rendering/'
              'AdvancedGraphics/AdvancedGraphicsPolicy.cs')
STAGE_PROFILE = ('unity_game/Assets/Afareet/Scripts/Rendering/'
                 'AdvancedGraphics/StageGraphicsProfile.cs')


class Q4PostFxContractTests(unittest.TestCase):
    """Q4 post/reflections (NFS §10 + §4): ACES/teal-gold, controlled
    bloom, light vignette, CA nitro/impact only, motion/radial blur by
    tier, planar-by-tier reflections, speed lines + radial blur nitro
    and reduced-motion gated, Camera.main cached. Static contract
    only; Q4 PASS needs owner-judged real-device video."""

    def _read(self, path):
        return (REPO_ROOT / path).read_text(encoding='utf-8')

    def test_ca_only_nitro_impact_and_radial_blur_tier_rm_gated(self):
        policy = self._read(POLICY)
        for token in ('ChromaticAberrationAmount', 'RadialBlurAmount',
                      'radialBlurScale: 0.45f', 'radialBlurScale: 1f',
                      'radialBlurScale: 0f'):
            self.assertIn(token, policy)
        pass_text = self._read(PASS)
        self.assertIn('PostFxPolicy.ChromaticAberrationAmount(', pass_text)
        self.assertIn('impactPulse', pass_text)
        self.assertIn('crash.Impacted += OnImpact', pass_text)
        self.assertIn('crash.Impacted -= OnImpact', pass_text)
        # No constant CA fringe in normal driving.
        self.assertNotIn('0.0016f + nitroBlend', pass_text)
        self.assertIn('"_RadialBlur"', pass_text)
        self.assertIn('PostFxPolicy.RadialBlurAmount(', pass_text)
        shader = self._read(SHADER)
        self.assertIn('_RadialBlur', shader)
        self.assertIn('SampleScene', shader)
        self.assertIn('smoothstep(0.25, 1.0, dist)', shader,
                      'radial blur periphery-weighted, centre sharp')

    def test_aces_teal_gold_controlled_bloom_light_vignette(self):
        shader = self._read(SHADER)
        self.assertIn('AcesFilm', shader)
        self.assertIn('_AcesAmount', shader)
        profile = self._read(STAGE_PROFILE)
        # ACES amount tier-scaled Low < Mid < High/Ultra.
        for token in ('MobileRenderTier.Low => 0.45f',
                      'MobileRenderTier.Mid => 0.75f'):
            self.assertIn(token, profile)
        policy = self._read(POLICY)
        self.assertIn('MaxBloomIntensity = 1.35f', policy)
        self.assertIn('ControlledBloomIntensity', self._read(PASS))
        self.assertIn('VignetteIntensity(grade.VignetteIntensity, nitroBlend)',
                      self._read(PASS))
        adv = self._read(ADV_PASS)
        self.assertIn('fg += (0.5f - lum) * 0.025f', adv,
                      'LUT teal shadows need green, not blue only')
        # Single post owner: superseded chain can never re-enable.
        self.assertIn('enabled = false;', adv)
        self.assertNotIn('enabled = s.Bloom || s.ColorGrading', adv)

    def test_planar_reflection_tiers_and_fake_fallback(self):
        adv_policy = self._read(ADV_POLICY)
        scales = re.findall(r'(?:true|false), ([\d.]+)f, [\d.]+f,\n\s+(?:true|false),',
                            adv_policy)
        self.assertEqual(['0', '0.35', '0.5', '0.65'], scales,
                         'Low fake-only, Mid/High/Ultra planar scales')
        planar = self._read(PLANAR)
        self.assertIn('PublishFallback', planar)
        self.assertIn('Matrix4x4.zero', planar,
                      'zero matrix -> PBR SH9 fake-env branch, not black')
        self.assertIn('reflectionCamera.enabled = false;', planar)
        self.assertIn('cachedMainCamera', planar)
        # Camera.main only inside the cache-miss branch.
        self.assertEqual(1, planar.count('= Camera.main'))

    def test_camera_main_cached_and_hot_path_prefs_cached(self):
        volumetric = self._read(VOLUMETRIC)
        self.assertIn('cachedMainCamera', volumetric)
        self.assertEqual(1, volumetric.count('= Camera.main'))
        self.assertIn('if (shader != null)', volumetric)
        self.assertIn('Destroy(coneMaterial)', volumetric)
        pass_text = self._read(PASS)
        self.assertNotIn('Camera.main', pass_text)
        for token in ('cachedEnabled', 'cachedBloomEnabled',
                      'cachedSpeedLinesEnabled', 'cachedReducedMotion',
                      'installedCamera'):
            self.assertIn(token, pass_text)
        # OnRenderImage must not re-read PlayerPrefs hooks per frame:
        # hook reads live in the 1 Hz resolve only.
        on_render = pass_text.split('private void OnRenderImage')[1]
        on_render = on_render.split('private RenderTexture RenderBloom')[0]
        self.assertNotIn('AfareetPostFxQualityHooks.', on_render)
        self.assertNotIn('ReducedMotion,', on_render.replace(
            'cachedReducedMotion,', ''))


if __name__ == '__main__':
    unittest.main()
