import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
FACTORY = ('unity_game/Assets/Afareet/Scripts/Rendering/'
           'AdvancedGraphics/PbrMaterialFactory.cs')
PBR_TEX = ('unity_game/Assets/Afareet/Scripts/Rendering/'
           'AdvancedGraphics/ProceduralPbrTextures.cs')
RUNTIME_MATS = 'unity_game/Assets/Afareet/Scripts/World/RuntimeMaterials.cs'
LIBRARY = 'unity_game/Assets/Afareet/Scripts/World/MaterialLibrary.cs'
PROC_TEX = 'unity_game/Assets/Afareet/Scripts/World/ProceduralTextures.cs'
PBR_SHADER = 'unity_game/Assets/Afareet/Resources/AfareetPbr.shader'


class Q4PbrContractTests(unittest.TestCase):
    """Q4 PBR/materials: cache-key fingerprints, append-only surfaces,
    periodic tiling noise, emission patterns/tiling, PBR routing with
    Lit fallback, clearcoat hook. Static contract only; Q4 PASS needs
    owner-judged device video and candidate art is not production."""

    def _read(self, path):
        return (REPO_ROOT / path).read_text(encoding='utf-8')

    def test_surface_enum_append_only_with_metal_and_neon(self):
        text = self._read(PBR_TEX)
        m = re.search(r'enum PbrSurface \{ ([^}]+) \}', text)
        self.assertIsNotNone(m)
        self.assertEqual(
            [s.strip() for s in m.group(1).split(',')],
            ['Asphalt', 'WetRoad', 'Concrete', 'BuildingFacade',
             'CarPaint', 'DesertSand', 'Water', 'Glass', 'Metal',
             'NeonStrip'])

    def test_factory_cache_key_fingerprints_all_parameters(self):
        text = self._read(FACTORY)
        self.assertIn('public static string CacheKey(', text)
        for token in ('Q(color)', 'Q(emissionColor)', 'Q(metallic)',
                      'Q(smoothness)', 'Q(reflectionStrength)',
                      'Q(clearcoat)', 'Q(tiling.x)'):
            self.assertIn(token, text)
        # HDR emission colour must stay unclamped (map is LDR).
        self.assertNotIn('Clamp01(emissionColor', text)
        self.assertIn('NOT clamped', text)

    def test_clearcoat_hook_is_guarded_and_shader_lacks_it(self):
        factory = self._read(FACTORY)
        self.assertIn('SetFloatIf(material, "_Clearcoat"', factory)
        self.assertIn('m.HasProperty(property)', factory)
        # Read-only shader check: hook is inert until shader declares it.
        self.assertNotIn('_Clearcoat', self._read(PBR_SHADER))

    def test_from_lit_material_infers_and_carries_hooks(self):
        text = self._read(FACTORY)
        self.assertIn('InferSurface(', text)
        self.assertIn('PbrSurface.Metal', text)
        self.assertIn('GetFloat(source, "_Clearcoat"', text)
        self.assertIn('GetTextureScale("_MainTex")', text)
        self.assertNotIn('PbrSurface.Concrete,\n                wetness',
                         text, 'no longer forces concrete')

    def test_periodic_noise_and_emission_tiling(self):
        text = self._read(PBR_TEX)
        self.assertIn('PeriodicFbm(u, v, 24, 24', text)
        self.assertNotIn('2.03f', text, 'non-integer freq seamed tiles')
        self.assertIn('SetTex(mat, "_EmissionMap", set.Emission, tiling)',
                      text)
        self.assertIn('KeepReadableForTests', text)
        self.assertIn('Apply(true, !KeepReadableForTests)', text)

    def test_glass_neon_metal_sets_and_uneven_roughness(self):
        text = self._read(PBR_TEX)
        for token in ('case PbrSurface.Metal:', 'case PbrSurface.NeonStrip:',
                      'metal = 0.92f'):
            self.assertIn(token, text)
        # Glass carries an emission pattern now.
        self.assertIn('surface == PbrSurface.Glass', text)
        # Previously-flat roughness values vary with noise.
        self.assertNotIn('rough = 0.9f;', text)
        self.assertNotIn('rough = 0.95f;', text)
        # No pretend-HDR emission/albedo values in RGBA32 maps.
        self.assertNotIn('1.4f, 0.85f', text)
        self.assertIn('Mathf.Clamp01(rough)', text)

    def test_named_cache_fingerprints_and_facade_glow(self):
        runtime = self._read(RUNTIME_MATS)
        self.assertIn('LitCacheKey(p)', runtime)
        self.assertIn('"glass|"', runtime)
        self.assertIn('"lit|"', runtime)
        self.assertNotIn('NamedCache[p.Name]', runtime)
        self.assertNotIn('NamedCache[name]', runtime)
        library = self._read(LIBRARY)
        self.assertIn('{windowGlow:0.00}', library)

    def test_library_routes_concrete_metal_sandstone_and_strip(self):
        library = self._read(LIBRARY)
        for token in ('PbrSurface.Concrete', 'PbrSurface.Metal',
                      'PbrSurface.DesertSand', 'PbrSurface.NeonStrip',
                      'EmissiveEdgeStrip', 'EnvConcretePbr_',
                      'EnvPaintedMetalPbr_'):
            self.assertIn(token, library)
        # Every PBR route keeps a RuntimeLit/Glass fallback.
        self.assertGreaterEqual(library.count('if (pbr != null) return pbr;'), 5)
        # Building glass opts into lit-window emission.
        self.assertIn('new Color(.55f, .40f, .24f)', library)
        # Facade stays Lit deliberately (variants + baked masonry).
        self.assertIn('Stays on RuntimeLit', library)

    def test_procedural_textures_hooks_and_honest_hdr(self):
        text = self._read(PROC_TEX)
        self.assertIn('KeepReadableForTests', text)
        self.assertIn('EdgeStripEmission', text)
        self.assertNotIn('lum = 1.35f', text)


if __name__ == '__main__':
    unittest.main()
