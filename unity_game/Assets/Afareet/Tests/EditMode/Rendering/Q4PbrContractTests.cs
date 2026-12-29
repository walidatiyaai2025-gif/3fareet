using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Rendering
{
    /// <summary>Q4 PBR/materials contract: full-parameter cache keys,
    /// append-only surfaces (Metal/NeonStrip), periodic-noise tiling,
    /// uneven roughness, glass/neon emission patterns, emission-map
    /// tiling, and FromLitMaterial surface inference + hooks.
    /// Static/EditMode contract only — Q4 PASS still needs
    /// owner-judged real-device video; candidate art is not production.</summary>
    public sealed class Q4PbrContractTests
    {
        private static AdvancedGraphicsSettings Settings =>
            AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Mid);

        [SetUp]
        public void SetUp()
        {
            ProceduralPbrTextures.KeepReadableForTests = true;
            ProceduralPbrTextures.ClearCacheForTests();
            PbrMaterialFactory.ClearCacheForTests();
        }

        [TearDown]
        public void TearDown()
        {
            ProceduralPbrTextures.KeepReadableForTests = false;
            ProceduralPbrTextures.ClearCacheForTests();
            PbrMaterialFactory.ClearCacheForTests();
        }

        [Test]
        public void SurfaceEnumIsAppendOnly()
        {
            // Seeds derive from enum values; renumbering would change
            // every existing surface's deterministic texture.
            Assert.That((int)PbrSurface.Asphalt, Is.EqualTo(0));
            Assert.That((int)PbrSurface.WetRoad, Is.EqualTo(1));
            Assert.That((int)PbrSurface.Concrete, Is.EqualTo(2));
            Assert.That((int)PbrSurface.BuildingFacade, Is.EqualTo(3));
            Assert.That((int)PbrSurface.CarPaint, Is.EqualTo(4));
            Assert.That((int)PbrSurface.DesertSand, Is.EqualTo(5));
            Assert.That((int)PbrSurface.Water, Is.EqualTo(6));
            Assert.That((int)PbrSurface.Glass, Is.EqualTo(7));
            Assert.That((int)PbrSurface.Metal, Is.EqualTo(8));
            Assert.That((int)PbrSurface.NeonStrip, Is.EqualTo(9));
        }

        [Test]
        public void CacheKeyFingerprintsEveryParameter()
        {
            string Key(Color c, Color e, float metal, float smooth,
                float refl, float coat, Vector2 tile) =>
                PbrMaterialFactory.CacheKey("SameName", c, PbrSurface.Concrete,
                    512, 0.1f, metal, smooth, e, tile, refl, coat, 0.92f,
                    Color.black, 3f, false);
            var baseKey = Key(Color.gray, Color.black, 0.1f, 0.5f, 0.6f, 0f,
                Vector2.one);
            Assert.That(Key(Color.red, Color.black, 0.1f, 0.5f, 0.6f, 0f,
                Vector2.one), Is.Not.EqualTo(baseKey), "colour");
            Assert.That(Key(Color.gray, Color.white * 2f, 0.1f, 0.5f, 0.6f,
                0f, Vector2.one), Is.Not.EqualTo(baseKey), "HDR emission");
            Assert.That(Key(Color.gray, Color.black, 0.9f, 0.5f, 0.6f, 0f,
                Vector2.one), Is.Not.EqualTo(baseKey), "metallic");
            Assert.That(Key(Color.gray, Color.black, 0.1f, 0.9f, 0.6f, 0f,
                Vector2.one), Is.Not.EqualTo(baseKey), "smoothness");
            Assert.That(Key(Color.gray, Color.black, 0.1f, 0.5f, 0.1f, 0f,
                Vector2.one), Is.Not.EqualTo(baseKey), "reflection");
            Assert.That(Key(Color.gray, Color.black, 0.1f, 0.5f, 0.6f, 0.8f,
                Vector2.one), Is.Not.EqualTo(baseKey), "clearcoat hook");
            Assert.That(Key(Color.gray, Color.black, 0.1f, 0.5f, 0.6f, 0f,
                new Vector2(2f, 1f)), Is.Not.EqualTo(baseKey), "tiling");
        }

        [Test]
        public void SameNameDifferentParametersDoNotCollide()
        {
            var a = PbrMaterialFactory.Create("Q4CollisionProbe", Color.gray,
                PbrSurface.Concrete, 0.1f, 0.1f, 0.5f, Color.black,
                Vector2.one);
            if (a == null) Assert.Ignore("Afareet/Pbr shader unavailable");
            var b = PbrMaterialFactory.Create("Q4CollisionProbe", Color.red,
                PbrSurface.Concrete, 0.1f, 0.1f, 0.5f, Color.white * 2f,
                Vector2.one);
            var again = PbrMaterialFactory.Create("Q4CollisionProbe",
                Color.gray, PbrSurface.Concrete, 0.1f, 0.1f, 0.5f,
                Color.black, Vector2.one);
            Assert.That(b, Is.Not.SameAs(a));
            Assert.That(again, Is.SameAs(a), "identical params share cache");
            Assert.That(b.GetColor("_EmissionColor").maxColorComponent,
                Is.GreaterThan(1.5f), "HDR emission colour unclamped");
        }

        [Test]
        public void InferSurfaceCoversRolesAndFallbacks()
        {
            Assert.That(PbrMaterialFactory.InferSurface(
                "GuardrailMetal", 0.6f, 0.5f, 0f, 0f),
                Is.EqualTo(PbrSurface.Metal));
            Assert.That(PbrMaterialFactory.InferSurface(
                "ShopWindow", 0.1f, 0.9f, 0f, 0f),
                Is.EqualTo(PbrSurface.Glass));
            Assert.That(PbrMaterialFactory.InferSurface(
                "NeonEdgeStrip", 0f, 0.8f, 0f, 0f),
                Is.EqualTo(PbrSurface.NeonStrip));
            Assert.That(PbrMaterialFactory.InferSurface(
                "PlainProp", 0.85f, 0.5f, 0f, 0f),
                Is.EqualTo(PbrSurface.Metal), "metallic heuristic");
            Assert.That(PbrMaterialFactory.InferSurface(
                "PlainProp", 0.2f, 0.9f, 0.8f, 0f),
                Is.EqualTo(PbrSurface.CarPaint), "clearcoat heuristic");
            Assert.That(PbrMaterialFactory.InferSurface(
                "PlainProp", 0.1f, 0.5f, 0f, 0f),
                Is.EqualTo(PbrSurface.Concrete), "neutral fallback");
            Assert.That(PbrMaterialFactory.InferSurface(
                "RingRoad", 0f, 0.5f, 0f, 0.9f),
                Is.EqualTo(PbrSurface.WetRoad));
        }

        [Test]
        public void FromLitMaterialInfersSurfaceAndCarriesHooks()
        {
            var lit = Resources.Load<Shader>("AfareetLit");
            if (lit == null) Assert.Ignore("AfareetLit shader unavailable");
            var source = new Material(lit) { name = "PropMetalTrim" };
            source.SetColor("_Color", new Color(0.4f, 0.42f, 0.46f));
            source.SetFloat("_Metallic", 0.9f);
            source.SetFloat("_Glossiness", 0.7f);
            source.SetFloat("_Clearcoat", 0.7f);
            source.SetTextureScale("_MainTex", new Vector2(3f, 2f));
            var twin = PbrMaterialFactory.FromLitMaterial(source, 0.2f);
            if (twin == null) Assert.Ignore("Afareet/Pbr shader unavailable");
            Assert.That(twin.GetTexture("_MainTex").name,
                Does.Contain("Metal"), "not forced onto concrete");
            Assert.That(twin.GetTextureScale("_MainTex"),
                Is.EqualTo(new Vector2(3f, 2f)), "tiling carries over");
            // Afareet/Pbr declares no _Clearcoat yet: the hook must be
            // guarded (no throw) and become live if the shader gains it.
            if (twin.HasProperty("_Clearcoat"))
                Assert.That(twin.GetFloat("_Clearcoat"),
                    Is.EqualTo(0.7f).Within(0.001f));
            Object.DestroyImmediate(source);
        }

        [Test]
        public void MetalMaskIsMetallicWithUnevenRoughness()
        {
            var set = ProceduralPbrTextures.Get(PbrSurface.Metal, Settings);
            var mask = set.Mask.GetPixels();
            float metalSum = 0f, roughMin = 1f, roughMax = 0f;
            foreach (var px in mask)
            {
                metalSum += px.r;
                roughMin = Mathf.Min(roughMin, px.b);
                roughMax = Mathf.Max(roughMax, px.b);
            }
            Assert.That(metalSum / mask.Length, Is.GreaterThan(0.8f));
            Assert.That(roughMax - roughMin, Is.GreaterThan(0.08f),
                "brushed roughness must vary");
        }

        [Test]
        public void ConcreteRoughnessIsUneven()
        {
            var set = ProceduralPbrTextures.Get(PbrSurface.Concrete, Settings);
            float min = 1f, max = 0f;
            foreach (var px in set.Mask.GetPixels())
            {
                min = Mathf.Min(min, px.b);
                max = Mathf.Max(max, px.b);
            }
            Assert.That(max - min, Is.GreaterThan(0.05f),
                "was a flat 0.9 before Q4");
        }

        [Test]
        public void GlassAndFacadeHaveLdrWindowEmission()
        {
            foreach (var surface in new[]
                     { PbrSurface.Glass, PbrSurface.BuildingFacade })
            {
                var set = ProceduralPbrTextures.Get(surface, Settings);
                Assert.That(set.Emission, Is.Not.Null, surface.ToString());
                int lit = 0;
                float max = 0f;
                foreach (var px in set.Emission.GetPixels())
                {
                    if (px.maxColorComponent > 0.05f) lit++;
                    max = Mathf.Max(max, px.maxColorComponent);
                }
                float fraction = (float)lit / (set.Emission.width *
                                                set.Emission.height);
                Assert.That(fraction, Is.InRange(0.01f, 0.6f),
                    surface + " sparse lit windows");
                Assert.That(max, Is.LessThanOrEqualTo(1.001f),
                    surface + " emission map is LDR; HDR is the colour");
            }
        }

        [Test]
        public void NeonStripCoreEmitsHousingDoesNot()
        {
            var set = ProceduralPbrTextures.Get(PbrSurface.NeonStrip, Settings);
            int size = set.Emission.width;
            float centre = set.Emission.GetPixel(size / 2, size / 2)
                .maxColorComponent;
            float edge = set.Emission.GetPixel(size / 2, 1)
                .maxColorComponent;
            Assert.That(centre, Is.GreaterThan(0.8f));
            Assert.That(edge, Is.LessThan(0.05f));
        }

        [Test]
        public void EmissionMapTilesWithTheSet()
        {
            var mat = PbrMaterialFactory.Create("Q4FacadeTiling",
                Color.white, PbrSurface.BuildingFacade, 0f, 0f, 0.5f,
                Color.white, new Vector2(3f, 5f));
            if (mat == null) Assert.Ignore("Afareet/Pbr shader unavailable");
            Assert.That(mat.GetTextureScale("_EmissionMap"),
                Is.EqualTo(new Vector2(3f, 5f)));
            Assert.That(mat.GetTextureScale("_MainTex"),
                Is.EqualTo(new Vector2(3f, 5f)));
        }

        [Test]
        public void PeriodicNoiseTilesWithoutSeam()
        {
            var set = ProceduralPbrTextures.Get(PbrSurface.Asphalt, Settings);
            int size = set.Albedo.width;
            double edgeDelta = 0, interiorDelta = 0;
            for (int y = 0; y < size; y += 7)
            {
                edgeDelta += Mathf.Abs(
                    set.Albedo.GetPixel(0, y).r -
                    set.Albedo.GetPixel(size - 1, y).r);
                interiorDelta += Mathf.Abs(
                    set.Albedo.GetPixel(size / 2, y).r -
                    set.Albedo.GetPixel(size / 2 - 1, y).r);
            }
            // Wrap edge must look like an ordinary texel step, not a seam.
            Assert.That(edgeDelta, Is.LessThan(interiorDelta * 4 + 0.5));
        }
    }
}
