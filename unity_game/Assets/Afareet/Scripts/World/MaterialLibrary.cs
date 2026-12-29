using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// AAA material library (worker1, materials/art direction). One named,
    /// cached material per surface role so cars, stages and environment
    /// passes share instances instead of minting per-call Lit() variants.
    /// All maps are code-generated (ProceduralTextures); no binary assets.
    ///
    /// Car slot contract (ProceduralCarMeshBuilder submesh order, AAA
    /// cars v2): body 0 paint / 1 dark trim / 2 glass / 3 accent /
    /// 4 headlight / 5 taillight / 6 interior / 7 bright trim; wheel
    /// 0 tire / 1 rim / 2 accent / 3 brake. BodySet/WheelSet take the
    /// builder's submesh count, so the pre-AAA 6/3 meshes and the AAA
    /// 8/4 meshes both get a correctly sized array from the same call.
    /// Documented material names: CarPaintVertexColor, CarGlassTinted,
    /// CarBrightTrim, CarBrakeSteel, CarInteriorMatte.
    /// </summary>
    public static class MaterialLibrary
    {
        private static string Hex(Color color) => ColorUtility.ToHtmlStringRGB(color);

        // ---- car ---------------------------------------------------------

        /// <summary>Clearcoat paint over metallic flake; vertex colour
        /// carries the builder's baked AO gradient (dark sills/arches).</summary>
        public static Material CarPaintVertexColor(Color paint, float emission = .18f)
        {
            var p = RuntimeMaterials.LitParams.Create(
                $"CarPaintVertexColor_{Hex(paint)}_{emission:0.00}", paint, .55f, .88f);
            p.Emission = emission;
            p.AlbedoMap = ProceduralTextures.PaintFlake();
            p.Tiling = new Vector2(3f, 3f);
            p.UseVertexColor = true;
            p.Clearcoat = 1f;
            p.ClearcoatSmoothness = .94f;
            p.FresnelColor = paint * .35f;
            p.FresnelPower = 3.2f;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Transparent tinted glass: interiors read face-on,
        /// fresnel reflection at grazing angles.</summary>
        public static Material CarGlassTinted() => RuntimeMaterials.Glass(
            "CarGlassTinted",
            new Color(.04f, .13f, .20f, .34f),
            new Color(.38f, .58f, .80f),
            fresnelPower: 2.6f, smoothness: .96f, useVertexColor: true);

        public static Material CarDarkTrim()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarDarkTrim", new Color(.014f, .014f, .022f), .35f, .55f);
            p.AlbedoMap = ProceduralTextures.Weave();
            p.Tiling = new Vector2(6f, 6f);
            p.UseVertexColor = true;
            return RuntimeMaterials.Lit(p);
        }

        public static Material CarAccentEmissive(Color accent)
        {
            var p = RuntimeMaterials.LitParams.Create(
                $"CarAccentEmissive_{Hex(accent)}", accent, .25f, .9f);
            p.Emission = 1.9f;
            p.UseVertexColor = true;
            return RuntimeMaterials.Lit(p);
        }

        public static Material CarHeadlight()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarHeadlight", new Color(.85f, .95f, 1f), .1f, .9f);
            p.Emission = 3.4f;
            p.Clearcoat = .6f;
            return RuntimeMaterials.Lit(p);
        }

        public static Material CarTaillight()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarTaillight", new Color(1f, .04f, .07f), .1f, .9f);
            p.Emission = 2.8f;
            p.Clearcoat = .6f;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Matte woven interior (dash/seats/console): near-zero
        /// specular so it reads as cloth/plastic through the glass.</summary>
        public static Material CarInteriorMatte()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarInteriorMatte", new Color(.05f, .045f, .06f), .02f, .28f);
            p.AlbedoMap = ProceduralTextures.Weave();
            p.Tiling = new Vector2(8f, 8f);
            p.UseVertexColor = true;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Bright trim: brushed metal, clearcoat sheen, fresnel
        /// catch-light (anisotropy approximated by the streak map).</summary>
        public static Material CarBrightTrim()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarBrightTrim", new Color(.62f, .66f, .72f), .95f, .9f);
            p.AlbedoMap = ProceduralTextures.BrushedMetal();
            p.Tiling = new Vector2(2f, 2f);
            p.UseVertexColor = true;
            p.Clearcoat = .5f;
            p.FresnelColor = new Color(.10f, .12f, .16f);
            p.FresnelPower = 2.4f;
            return RuntimeMaterials.Lit(p);
        }

        public static Material CarTire()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarTire", new Color(.009f, .009f, .013f), .05f, .38f);
            p.AlbedoMap = ProceduralTextures.Weave();
            p.Tiling = new Vector2(10f, 3f);
            p.UseVertexColor = true;
            return RuntimeMaterials.Lit(p);
        }

        public static Material CarRim(bool hero)
        {
            var p = RuntimeMaterials.LitParams.Create(
                hero ? "CarRimHero" : "CarRimRival",
                hero ? new Color(.55f, .34f, .08f) : new Color(.32f, .34f, .38f),
                .9f, .82f);
            p.AlbedoMap = ProceduralTextures.BrushedMetal();
            p.Clearcoat = .4f;
            p.UseVertexColor = true;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Brake disc steel: bright, brushed, heat-tinted fresnel.</summary>
        public static Material CarBrakeSteel()
        {
            var p = RuntimeMaterials.LitParams.Create(
                "CarBrakeSteel", new Color(.42f, .44f, .48f), .92f, .62f);
            p.AlbedoMap = ProceduralTextures.BrushedMetal();
            p.Tiling = new Vector2(3f, 3f);
            p.UseVertexColor = true;
            p.FresnelColor = new Color(.06f, .04f, .05f);
            p.FresnelPower = 2.8f;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Body materials in builder submesh order, sized to
        /// <paramref name="submeshCount"/> (6 pre-AAA, 8 AAA).</summary>
        public static Material[] CarBodySet(Color paint, Color accent, bool isHero, int submeshCount)
        {
            var slots = new[]
            {
                CarPaintVertexColor(paint, isHero ? .22f : .14f),
                CarDarkTrim(),
                CarGlassTinted(),
                CarAccentEmissive(accent),
                CarHeadlight(),
                CarTaillight(),
                CarInteriorMatte(),
                CarBrightTrim(),
            };
            return SizeTo(slots, submeshCount);
        }

        /// <summary>Wheel materials in builder submesh order (3 pre-AAA,
        /// 4 with brake disc).</summary>
        public static Material[] CarWheelSet(Color accent, bool isHero, int submeshCount)
        {
            var slots = new[]
            {
                CarTire(),
                CarRim(isHero),
                CarAccentEmissive(accent),
                CarBrakeSteel(),
            };
            return SizeTo(slots, submeshCount);
        }

        private static Material[] SizeTo(Material[] slots, int count)
        {
            if (count <= 0) return System.Array.Empty<Material>();
            if (count == slots.Length) return slots;
            var sized = new Material[count];
            for (var i = 0; i < count; i++)
                sized[i] = slots[Mathf.Min(i, slots.Length - 1)];
            return sized;
        }

        // ---- environment ---------------------------------------------------

        /// <summary>Road asphalt on Afareet/Pbr (procedural asphalt /
        /// wet-road set, planar-reflection ready). Wet variant sets
        /// _Wetness so streetlights streak. Falls back to the RuntimeLit
        /// material below when the PBR shader is unavailable.</summary>
        public static Material Asphalt(bool wet = false)
        {
            var pbr = PbrMaterialFactory.Create(
                wet ? "EnvAsphaltWetPbr" : "EnvAsphaltPbr",
                wet ? new Color(.10f, .11f, .15f) : new Color(.20f, .21f, .27f),
                wet ? PbrSurface.WetRoad : PbrSurface.Asphalt,
                wet ? 0.9f : 0.15f, .1f, wet ? .9f : .55f,
                Color.black, new Vector2(3f, 6f), wet ? 0.85f : 0.4f);
            if (pbr != null) return pbr;
            var p = RuntimeMaterials.LitParams.Create(
                wet ? "EnvAsphaltWet" : "EnvAsphalt",
                wet ? new Color(.07f, .08f, .11f) : new Color(.17f, .18f, .24f),
                wet ? .35f : .18f, wet ? .92f : .58f);
            p.AlbedoMap = ProceduralTextures.Asphalt();
            p.Tiling = new Vector2(3f, 6f);
            p.Clearcoat = wet ? .8f : .12f;
            p.ClearcoatSmoothness = .9f;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Cast concrete on Afareet/Pbr (neutral concrete set,
        /// tint owns colour, uneven-roughness mask + normal detail).
        /// Falls back to the RuntimeLit material when the PBR shader
        /// is unavailable.</summary>
        public static Material Concrete(Color tint)
        {
            var pbr = PbrMaterialFactory.Create(
                $"EnvConcretePbr_{Hex(tint)}", tint, PbrSurface.Concrete,
                0.1f, .12f, .46f, Color.black, new Vector2(2f, 2f), 0.35f);
            if (pbr != null) return pbr;
            var p = RuntimeMaterials.LitParams.Create(
                $"EnvConcrete_{Hex(tint)}", tint, .12f, .46f);
            p.AlbedoMap = ProceduralTextures.Concrete();
            p.Tiling = new Vector2(2f, 2f);
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Facade with lit-window emission map. Variant selects
        /// the window pattern; tint owns the masonry colour; windowGlow
        /// is the HDR multiplier over the LDR emission map and is part
        /// of the material name/cache fingerprint (two glows under one
        /// tint+variant must not collide). Stays on RuntimeLit for now:
        /// the PBR BuildingFacade set is a single fixed pattern with
        /// baked masonry colour, so routing here would drop variants
        /// and double-tint; BuildingGlass covers the PBR glass role.</summary>
        public static Material Facade(Color tint, int variant = 0, float windowGlow = 1.15f)
        {
            ProceduralTextures.Facade(variant, out var albedo, out var emission);
            var p = RuntimeMaterials.LitParams.Create(
                $"EnvFacade{variant}_{Hex(tint)}_{windowGlow:0.00}", tint, .18f, .42f);
            p.AlbedoMap = albedo;
            p.EmissionMap = emission;
            p.EmissionIsColor = true;
            p.EmissionColor = Color.white * windowGlow;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Building curtain glass on Afareet/Pbr (glass set +
        /// planar reflection; opaque, interiors are not modelled behind
        /// it). Falls back to the transparent AfareetGlass material when
        /// the PBR shader is unavailable.</summary>
        public static Material BuildingGlass()
        {
            // Warm emission colour opts into the glass set's sparse
            // lit-window emission map (black would keep it dark).
            var pbr = PbrMaterialFactory.Create(
                "EnvBuildingGlassPbr", new Color(.06f, .14f, .22f),
                PbrSurface.Glass, 0.35f, .1f, .95f,
                new Color(.55f, .40f, .24f), Vector2.one, 0.9f);
            if (pbr != null) return pbr;
            return RuntimeMaterials.Glass(
                "EnvBuildingGlass",
                new Color(.03f, .09f, .16f, .62f),
                new Color(.30f, .50f, .78f),
                fresnelPower: 2.0f, smoothness: .98f);
        }

        /// <summary>Sandstone/desert ground on Afareet/Pbr (ripple
        /// normal detail, uneven roughness); RuntimeLit fallback.</summary>
        public static Material Sandstone(Color tint)
        {
            var pbr = PbrMaterialFactory.Create(
                $"EnvSandstonePbr_{Hex(tint)}", tint, PbrSurface.DesertSand,
                0f, .05f, .32f, Color.black, new Vector2(6f, 6f), 0.25f);
            if (pbr != null) return pbr;
            var p = RuntimeMaterials.LitParams.Create(
                $"EnvSandstone_{Hex(tint)}", tint, .05f, .32f);
            p.AlbedoMap = ProceduralTextures.Sand();
            p.Tiling = new Vector2(6f, 6f);
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Painted/brushed metal on Afareet/Pbr (Metal set:
        /// mask metallic + brushed roughness; clearcoat hook carried
        /// for when the PBR shader declares it); RuntimeLit fallback
        /// keeps the live clearcoat lobe.</summary>
        public static Material PaintedMetal(Color tint, float emission = 0f)
        {
            var pbr = PbrMaterialFactory.Create(
                $"EnvPaintedMetalPbr_{Hex(tint)}_{emission:0.00}", tint,
                PbrSurface.Metal, 0.15f, .65f, .72f, tint * emission,
                Vector2.one, 0.6f, clearcoat: .35f);
            if (pbr != null) return pbr;
            var p = RuntimeMaterials.LitParams.Create(
                $"EnvPaintedMetal_{Hex(tint)}_{emission:0.00}", tint, .65f, .72f);
            p.AlbedoMap = ProceduralTextures.BrushedMetal();
            p.Emission = emission;
            p.Clearcoat = .35f;
            return RuntimeMaterials.Lit(p);
        }

        /// <summary>Emissive edge strip (kerb/guardrail/arch neon trim):
        /// dark housing with a bright segmented core. PBR NeonStrip set
        /// when available; RuntimeLit fallback uses the matching
        /// procedural emission mask. Colour+intensity+repeat are all in
        /// the cache fingerprint, so variants never collide. Candidate
        /// art direction, not production-approved.</summary>
        public static Material EmissiveEdgeStrip(Color color,
            float intensity = 2.2f, float repeat = 4f)
        {
            var tiling = new Vector2(Mathf.Max(1f, repeat), 1f);
            var housing = new Color(color.r * 0.08f, color.g * 0.08f,
                color.b * 0.08f, 1f);
            var pbr = PbrMaterialFactory.Create(
                $"EnvEdgeStripPbr_{Hex(color)}_{intensity:0.00}_{repeat:0.0}",
                housing, PbrSurface.NeonStrip,
                0.2f, .2f, .82f, color * intensity, tiling, 0.5f,
                clearcoat: .4f);
            if (pbr != null) return pbr;
            var p = RuntimeMaterials.LitParams.Create(
                $"EnvEdgeStrip_{Hex(color)}_{intensity:0.00}_{repeat:0.0}",
                housing, .2f, .82f);
            p.EmissionMap = ProceduralTextures.EdgeStripEmission();
            p.EmissionIsColor = true;
            p.EmissionColor = color * intensity;
            p.Tiling = tiling;
            p.Clearcoat = .4f;
            return RuntimeMaterials.Lit(p);
        }
    }
}
