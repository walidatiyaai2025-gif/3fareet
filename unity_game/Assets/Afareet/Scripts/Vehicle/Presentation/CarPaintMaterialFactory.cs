using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle.Presentation
{
    /// <summary>
    /// Material factory for the presentation layer: glossy clearcoat paint
    /// with environment reflections, chrome-ish rims and detailed tire
    /// sidewalls. Shaders live in Resources (CarPresentation*.shader) so
    /// they survive player-build shader stripping — the same rule
    /// VfxMaterials documents for particles.
    ///
    /// Vertex-colour compatible: the paint shader multiplies albedo by
    /// lerp(white, vertexColour, _VertexColorStrength), so the procedural
    /// body mesh keeps its baked panel shading/accents under the gloss.
    /// Materials are cached per (colour, tier); ApplyToCar swaps only the
    /// documented submesh slots (ProceduralCarMeshBuilder indices) and
    /// leaves glass/interior/lamp slots untouched.
    /// </summary>
    public static class CarPaintMaterialFactory
    {
        private static readonly Dictionary<string, Material> Cache =
            new Dictionary<string, Material>();

        public static Shader PaintShader => Resources.Load<Shader>("CarPresentationPaint");
        public static Shader GlowShader => Resources.Load<Shader>("CarPresentationGlow");

        /// <summary>Clearcoat paint. Returns null if the Resources shader is
        /// missing (caller keeps the existing material — never a magenta car).</summary>
        public static Material ClearcoatPaint(Color paint, int tier)
        {
            var key = $"paint-{ColorUtility.ToHtmlStringRGBA(paint)}-{CarPresentationPolicy.ClampTier(tier)}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = PaintShader;
            if (shader == null) return null;
            var material = new Material(shader) { name = "AFAREET_CLEARCOAT_" + key };
            material.SetColor("_Color", paint);
            // Concept lacquer: low metallic keeps the deep-violet body
            // colour, high smoothness + strong env term put the neon
            // reflections on the panels instead of a grey sheen.
            material.SetFloat("_Metallic", 0.15f);
            material.SetFloat("_Smoothness", 0.95f);
            material.SetFloat("_Clearcoat", CarPresentationPolicy.ClearcoatStrength(tier));
            material.SetFloat("_ClearcoatSmoothness", 0.98f);
            material.SetFloat("_EnvReflection", 1.35f);
            material.SetFloat("_FlakeStrength", CarPresentationPolicy.PaintFlakeStrength(tier));
            material.SetFloat("_VertexColorStrength", 0.7f);
            Cache[key] = material;
            return material;
        }

        /// <summary>Concept gold rim (hero default): bronze-gold metal,
        /// near-mirror env reflection so the rim ring reads against the
        /// dark tire and wet asphalt exactly as in the target image.</summary>
        public static Material GoldRim(int tier) =>
            MetalTrim("gold-rim", CarPresentationPolicy.GoldRim, tier, 1.45f);

        /// <summary>Concept gold accent (hero default): roof/trim/graphic
        /// slots in metallic gold paint — reflective, not emissive neon.</summary>
        public static Material GoldAccent(int tier) =>
            MetalTrim("gold-accent", CarPresentationPolicy.GoldAccent, tier, 1.35f);

        /// <summary>Polished chrome rim for rivals, so the hero's gold
        /// wheels stay a hero-only signature.</summary>
        public static Material ChromeRim(int tier) =>
            MetalTrim("rim", new Color(0.82f, 0.85f, 0.9f), tier, 1.5f);

        private static Material MetalTrim(string keyName, Color color, int tier, float envReflection)
        {
            var key = $"{keyName}-{CarPresentationPolicy.ClampTier(tier)}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = PaintShader;
            if (shader == null) return null;
            var material = new Material(shader) { name = "AFAREET_" + keyName.ToUpperInvariant() };
            material.SetColor("_Color", color);
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Smoothness", 0.96f);
            material.SetFloat("_Clearcoat", 0.4f);
            material.SetFloat("_ClearcoatSmoothness", 0.98f);
            material.SetFloat("_EnvReflection", envReflection);
            material.SetFloat("_FlakeStrength", 0f);
            material.SetFloat("_VertexColorStrength", 0.35f);
            Cache[key] = material;
            return material;
        }

        /// <summary>Tire rubber with a procedural sidewall ring + lettering
        /// hint in the shader (driven by _SidewallDetail and mesh UV/vertex
        /// colour); matte so the rim shine carries the wheel.</summary>
        public static Material TireSidewall(int tier)
        {
            var key = $"tire-{CarPresentationPolicy.ClampTier(tier)}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = PaintShader;
            if (shader == null) return null;
            var material = new Material(shader) { name = "AFAREET_TIRE_SIDEWALL" };
            material.SetColor("_Color", new Color(0.035f, 0.035f, 0.04f));
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.32f);
            material.SetFloat("_Clearcoat", 0f);
            material.SetFloat("_EnvReflection", 0.35f);
            material.SetFloat("_FlakeStrength", 0f);
            material.SetFloat("_VertexColorStrength", 0.6f);
            material.SetFloat("_SidewallDetail",
                CarPresentationPolicy.ClampTier(tier) == CarPresentationPolicy.TierLow ? 0f : 1f);
            Cache[key] = material;
            return material;
        }

        /// <summary>Additive glow material (underglow pool, lamp halos, brake
        /// halo, exhaust flame). Always binds the soft radial sprite texture
        /// so quads/cones can never render as grey squares; colour/intensity
        /// are per-renderer via MaterialPropertyBlock (_Color).</summary>
        public static Material AdditiveGlow()
        {
            if (Cache.TryGetValue("glow", out var cached) && cached != null) return cached;
            var shader = GlowShader;
            if (shader == null) return null;
            var material = new Material(shader) { name = "AFAREET_CAR_PRESENTATION_GLOW" };
            material.SetTexture("_MainTex", VfxMaterials.SoftSprite());
            material.renderQueue = 3100;
            Cache["glow"] = material;
            return material;
        }

        /// <summary>
        /// Swap paint/trim/wheel slots on every body &amp; wheel renderer
        /// under <paramref name="carRoot"/> (all LODs). Slot indices are the
        /// ProceduralCarMeshBuilder contract: body 0 paint, 7 bright trim;
        /// wheel 0 tire, 1 rim. Other slots keep their existing materials.
        /// Safe to call repeatedly; unknown renderer layouts are left alone.
        /// </summary>
        public static int ApplyToCar(Transform carRoot, Color paint, int tier,
            bool conceptGold = false)
        {
            if (carRoot == null) return 0;
            var paintMaterial = ClearcoatPaint(paint, tier);
            var rimMaterial = conceptGold ? GoldRim(tier) : ChromeRim(tier);
            var accentMaterial = conceptGold ? GoldAccent(tier) : null;
            var tireMaterial = TireSidewall(tier);
            if (paintMaterial == null && rimMaterial == null && tireMaterial == null) return 0;

            var swapped = 0;
            foreach (var renderer in carRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0) continue;
                var isWheel = renderer.name.StartsWith("Wheel");
                var isBody = renderer.name.StartsWith("Body");
                if (!isWheel && !isBody) continue;

                var changed = false;
                if (isBody && paintMaterial != null &&
                    materials.Length > ProceduralCarMeshBuilder.SubmeshPaint &&
                    materials[ProceduralCarMeshBuilder.SubmeshPaint] != paintMaterial)
                {
                    materials[ProceduralCarMeshBuilder.SubmeshPaint] = paintMaterial;
                    changed = true;
                }
                // Concept gold: accent graphic + bright-trim slots become
                // metallic gold (hero default only; rivals/spirit keep
                // their emissive accent identity).
                if (isBody && accentMaterial != null)
                {
                    foreach (var slot in new[]
                    {
                        ProceduralCarMeshBuilder.SubmeshAccent,
                        ProceduralCarMeshBuilder.SubmeshBrightTrim,
                    })
                    {
                        if (materials.Length > slot && materials[slot] != accentMaterial)
                        {
                            materials[slot] = accentMaterial;
                            changed = true;
                        }
                    }
                }
                if (isWheel && materials.Length > ProceduralCarMeshBuilder.WheelSubmeshRim)
                {
                    if (tireMaterial != null &&
                        materials[ProceduralCarMeshBuilder.WheelSubmeshTire] != tireMaterial)
                    {
                        materials[ProceduralCarMeshBuilder.WheelSubmeshTire] = tireMaterial;
                        changed = true;
                    }
                    if (rimMaterial != null &&
                        materials[ProceduralCarMeshBuilder.WheelSubmeshRim] != rimMaterial)
                    {
                        materials[ProceduralCarMeshBuilder.WheelSubmeshRim] = rimMaterial;
                        changed = true;
                    }
                    if (accentMaterial != null &&
                        materials.Length > ProceduralCarMeshBuilder.WheelSubmeshAccent &&
                        materials[ProceduralCarMeshBuilder.WheelSubmeshAccent] != accentMaterial)
                    {
                        materials[ProceduralCarMeshBuilder.WheelSubmeshAccent] = accentMaterial;
                        changed = true;
                    }
                }
                if (!changed) continue;
                renderer.sharedMaterials = materials;
                swapped++;
            }
            return swapped;
        }
    }
}
