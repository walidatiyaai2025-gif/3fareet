using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.NeonNight
{
    /// <summary>
    /// Self-installing neon-night applier. No shared-file edits needed:
    /// it publishes shader globals, boosts the EXISTING Afareet/Pbr road
    /// materials to the per-stage wetness/reflection targets (cairo_night
    /// road was _Wetness 0.15 — dry slab; now 0.68 wet neon street) and
    /// rescales existing Neon* emissive materials to the capped HDR
    /// emission so signs glow saturated instead of blowing to white.
    /// Stage is inferred from road material names the builders already
    /// create; SetStage() overrides.
    ///
    /// MERGE POINTS for the integrator (optional, one line each):
    /// 1. AdvancedGraphicsBootstrap.SetStage -> NeonNightBootstrap.SetStage(id)
    /// 2. AfareetPostFxPass bloom: threshold/knee/intensity =
    ///    NeonNightBootstrap.Current (BloomThreshold/BloomSoftKnee/
    ///    BloomIntensity) instead of its stage values, or blend.
    /// 3. CairoNightLightingPolicy.Hierarchy fog -> Current Fog* values
    ///    per stage (this pass only publishes _NeonNightFog* globals for
    ///    its own shaders; it never fights the 2 Hz hierarchy applier).
    /// 4. Road material swap to Afareet/NeonNightWetAsphalt for the
    ///    anisotropic streak-smear reflection (globals already fed).
    /// 5. Post grade: _NeonNightGrade* globals (saturation/contrast/
    ///    teal-shadow/orange-highlight/vignette) into the post pass.
    /// 6. VolumetricLightPass intensity *= _NeonNightVolumetric;
    ///    vehicle underglow pool = _NeonNightUnderglowColor/Intensity;
    ///    sign placement density = Current.SignDensityPer100m.
    /// Acceptance: CONCEPT_ACCEPTANCE_NEON.md in this folder — the
    /// concept is NOT met until a device screenshot matches it.
    /// </summary>
    public sealed class NeonNightBootstrap : MonoBehaviour
    {
        private static NeonNightBootstrap instance;
        private string stageId = "cairo_night";
        private bool stagePinned;
        private float scanTimer;
        private string lastLogged;
        private NeonLightStreaks streaks;
        private NeonSkylineGlow skyline;

        // Base values captured before first boost, keyed by material
        // instance id, so re-scans/stage changes are idempotent.
        private readonly Dictionary<ulong, float> baseWetness = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, float> baseReflection = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, float> baseSmoothness = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, Color> baseEmission = new Dictionary<ulong, Color>();
        private readonly Dictionary<ulong, Shader> baseShader = new Dictionary<ulong, Shader>();
        private Shader wetAsphaltShader;
        private int wetShaderSwaps;

        public static NeonNightBootstrap Instance => instance;
        public static NeonNightSettings Current { get; private set; } =
            NeonNightPolicy.For(MobileRenderTier.Mid, "cairo_night");
        public string StageId => stageId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (instance != null) return;
            var go = new GameObject("AfareetNeonNight");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<NeonNightBootstrap>();
        }

        /// <summary>Merge-point API: pin the stage (race start).</summary>
        public static void SetStage(string id)
        {
            if (instance == null) Install();
            instance.stageId = NeonNightPolicy.NormalizeStageId(id);
            instance.stagePinned = true;
            instance.Apply();
            instance.ScanMaterials();
        }

        private void Awake()
        {
            streaks = gameObject.AddComponent<NeonLightStreaks>();
            skyline = gameObject.AddComponent<NeonSkylineGlow>();
            MobileRenderQualityController.TierChanged += OnTierChanged;
            Apply();
        }

        private void OnDestroy()
        {
            MobileRenderQualityController.TierChanged -= OnTierChanged;
            if (instance == this) instance = null;
        }

        private void OnTierChanged(QualityTierBudget budget) => Apply();

        private void Update()
        {
            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer > 0f) return;
            scanTimer = 1.0f;
            ScanMaterials();
        }

        public void Apply()
        {
            Current = NeonNightPolicy.For(
                MobileRenderQualityController.CurrentTier, stageId);
            var s = Current;
            Shader.SetGlobalFloat("_NeonNightWetness", s.Wetness);
            Shader.SetGlobalFloat("_NeonNightReflectionStrength", s.ReflectionStrength);
            Shader.SetGlobalFloat("_NeonNightReflectionDistort", s.ReflectionDistort);
            Shader.SetGlobalFloat("_NeonNightEmission", s.NeonEmission);
            Shader.SetGlobalFloat("_NeonNightBloomThreshold", s.BloomThreshold);
            Shader.SetGlobalFloat("_NeonNightBloomSoftKnee", s.BloomSoftKnee);
            Shader.SetGlobalFloat("_NeonNightBloomIntensity", s.BloomIntensity);
            // G95 atmosphere: fog globals come from the single fog
            // source (CairoNightLightingPolicy.FogForStage), matching
            // RenderSettings exactly; skyline/horizon/volumetric
            // globals boosted to concept strength.
            var fog = CairoNightLightingPolicy.FogForStage(stageId);
            Shader.SetGlobalColor("_NeonNightFogColor",
                new Color(fog.R, fog.G, fog.B, 1f));
            Shader.SetGlobalFloat("_NeonNightFogDensity", fog.Density);
            Shader.SetGlobalFloat("_NeonNightSkylineGlow",
                Mathf.Min(1.6f, s.SkylineGlow * 1.45f));
            Shader.SetGlobalFloat("_NeonNightStreakIntensity", s.StreakIntensity);
            Shader.SetGlobalFloat("_NeonNightSignFlicker", s.SignFlicker);
            Shader.SetGlobalFloat("_NeonNightSignDensity", s.SignDensityPer100m);
            Shader.SetGlobalFloat("_NeonNightVolumetric",
                Mathf.Min(1.2f, s.VolumetricIntensity * 1.3f));
            Shader.SetGlobalFloat("_NeonNightGradeSaturation", s.GradeSaturation);
            Shader.SetGlobalFloat("_NeonNightGradeContrast", s.GradeContrast);
            Shader.SetGlobalFloat("_NeonNightGradeTealShadow", s.GradeTealShadow);
            Shader.SetGlobalFloat("_NeonNightGradeOrangeHighlight", s.GradeOrangeHighlight);
            Shader.SetGlobalFloat("_NeonNightVignette", s.Vignette);
            Shader.SetGlobalColor("_NeonNightUnderglowColor",
                new Color(s.UnderglowR, s.UnderglowG, s.UnderglowB, 1f));
            Shader.SetGlobalFloat("_NeonNightUnderglowIntensity", s.UnderglowIntensity);
            Shader.SetGlobalFloat("_NeonNightHorizonWarmth",
                Mathf.Min(1.7f, s.HorizonWarmth * 1.6f));
            if (streaks != null) streaks.Configure(s);
            if (skyline != null) skyline.Configure(s);
        }

        /// <summary>Boost existing road + neon materials in place.
        /// Materials are shared/cached by the builders, so this is a
        /// handful of SetFloat calls at 1 Hz, not per-renderer work.</summary>
        private void ScanMaterials()
        {
            string inferred = null;
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material == null || material.shader == null) continue;
                string name = material.name;
                if (NeonNightPolicy.IsRoadMaterialName(name))
                {
                    inferred = inferred ??
                        NeonNightPolicy.StageIdFromRoadMaterialName(name);
                    BoostRoad(material);
                }
                else if (NeonNightPolicy.IsNeonMaterialName(name))
                {
                    BoostNeon(material);
                }
            }
            if (!stagePinned && inferred != null && inferred != stageId)
            {
                stageId = inferred;
                Apply();
                ScanMaterials(); // re-boost with the right stage targets
                return;
            }
            string logLine = "AFAREET_NEON_NIGHT_ACTIVE stage=" + stageId +
                " tier=" + MobileRenderQualityController.CurrentTier +
                " wetness=" + Current.Wetness.ToString("0.00") +
                " emission=" + Current.NeonEmission.ToString("0.0") +
                " streaks=" + Current.StreakMax +
                " wetShaderSwaps=" + wetShaderSwaps +
                " density=" + Current.SignDensityPer100m.ToString("0") +
                " cost=" + NeonNightPolicy.EstimatedCostScore(
                    MobileRenderQualityController.CurrentTier, Current)
                    .ToString("0") + "/" + NeonNightPolicy.CostBudget(
                    MobileRenderQualityController.CurrentTier).ToString("0") +
                " verified=false";
            if (logLine != lastLogged)
            {
                lastLogged = logLine;
                Debug.Log(logLine);
            }
        }

        private void BoostRoad(Material material)
        {
            if (!material.HasProperty("_Wetness")) return;
            SwapWetAsphaltShader(material);
            ulong id = EntityId.ToULong(material.GetEntityId());
            if (!baseWetness.ContainsKey(id))
            {
                baseWetness[id] = material.GetFloat("_Wetness");
                baseReflection[id] = material.HasProperty("_ReflectionStrength")
                    ? material.GetFloat("_ReflectionStrength") : 0.5f;
                baseSmoothness[id] = material.HasProperty("_Smoothness")
                    ? material.GetFloat("_Smoothness") : 0.5f;
            }
            // Never make a road drier/less reflective than authored.
            // (Runs after the swap: the wet shader exposes the same
            // _Wetness/_ReflectionStrength/_Smoothness properties.)
            material.SetFloat("_Wetness",
                Mathf.Max(baseWetness[id], Current.Wetness));
            if (material.HasProperty("_ReflectionStrength"))
                material.SetFloat("_ReflectionStrength",
                    Mathf.Max(baseReflection[id], Current.ReflectionStrength));
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", Mathf.Max(
                    baseSmoothness[id], 0.55f + Current.Wetness * 0.4f));
        }

        /// <summary>Convergence wiring (deferred merge point 4): road
        /// materials switch to Afareet/NeonNightWetAsphalt on Mid+
        /// (anisotropic neon streak smear + planar reflection globals
        /// it already reads); Low keeps the boosted PBR road (perf).
        /// Albedo/tint carry over; the authored shader is restored if
        /// the tier drops to Low. Materials are shared/cached, so the
        /// swap happens once per material, not per renderer.</summary>
        private void SwapWetAsphaltShader(Material material)
        {
            ulong id = EntityId.ToULong(material.GetEntityId());
            bool wantWet = MobileRenderQualityController.CurrentTier
                >= MobileRenderTier.Mid;
            if (!wantWet)
            {
                Shader authored;
                if (wetAsphaltShader != null &&
                    material.shader == wetAsphaltShader &&
                    baseShader.TryGetValue(id, out authored) &&
                    authored != null)
                {
                    material.shader = authored;
                    wetShaderSwaps = Mathf.Max(0, wetShaderSwaps - 1);
                }
                return;
            }
            if (wetAsphaltShader == null)
                wetAsphaltShader = Shader.Find("Afareet/NeonNightWetAsphalt");
            if (wetAsphaltShader == null ||
                material.shader == wetAsphaltShader) return;
            var color = material.HasProperty("_Color")
                ? material.GetColor("_Color") : Color.white;
            var mainTex = material.HasProperty("_MainTex")
                ? material.GetTexture("_MainTex") : null;
            var bumpTex = material.HasProperty("_BumpMap")
                ? material.GetTexture("_BumpMap") : null;
            if (!baseShader.ContainsKey(id))
                baseShader[id] = material.shader;
            material.shader = wetAsphaltShader;
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (mainTex != null && material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", mainTex);
            if (bumpTex != null && material.HasProperty("_BumpMap"))
                material.SetTexture("_BumpMap", bumpTex);
            wetShaderSwaps++;
        }

        private void BoostNeon(Material material)
        {
            if (!material.HasProperty("_EmissionColor")) return;
            ulong id = EntityId.ToULong(material.GetEntityId());
            if (!baseEmission.ContainsKey(id))
                baseEmission[id] = material.GetColor("_EmissionColor");
            Color baseColor = baseEmission[id];
            float max = baseColor.maxColorComponent;
            if (max < 0.05f) return; // not an emissive sign material
            // Rescale hue-preservingly to the capped HDR emission:
            // saturated colour survives bloom, whites do not clip.
            float target = Mathf.Min(Current.NeonEmission,
                NeonNightPolicy.EmissionCeiling);
            material.SetColor("_EmissionColor", baseColor * (target / max));
            if (material.HasProperty("_EmissionMap") &&
                material.GetTexture("_EmissionMap") == null)
                material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
        }
    }
}
