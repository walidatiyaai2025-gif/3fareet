using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using Afareet.Rendering.GradePerf;
using Afareet.Rendering.NeonNight;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Quality hooks for the post chain. Worker 6 (quality settings) and the
    /// settings UI toggle effects through these statics or the equivalent
    /// PlayerPrefs keys in PostFxPolicy; tier selection itself stays with
    /// MobileRenderQualityController via "afareet.render_quality".
    /// </summary>
    public static class AfareetPostFxQualityHooks
    {
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(PostFxPolicy.EnabledKey, 1) == 1;
            set { PlayerPrefs.SetInt(PostFxPolicy.EnabledKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool BloomEnabled
        {
            get => PlayerPrefs.GetInt(PostFxPolicy.BloomKey, 1) == 1;
            set { PlayerPrefs.SetInt(PostFxPolicy.BloomKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool SpeedLinesEnabled
        {
            get => PlayerPrefs.GetInt(PostFxPolicy.SpeedLinesKey, 1) == 1;
            set { PlayerPrefs.SetInt(PostFxPolicy.SpeedLinesKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>"auto" (per-stage default), "dry", "wet" or "rain".</summary>
        public static string WeatherOverride
        {
            get => PlayerPrefs.GetString(PostFxPolicy.WeatherKey, "auto");
            set { PlayerPrefs.SetString(PostFxPolicy.WeatherKey, value ?? "auto"); PlayerPrefs.Save(); }
        }
    }

    /// <summary>
    /// Built-in-RP post-processing chain (bloom / split-tone grade / vignette
    /// / chromatic aberration / procedural speed lines / edge flash / grain),
    /// self-installing on the racing and menu cameras like the other passes.
    /// SINGLE POST OWNER: the advanced-graphics bloom scaling, ACES
    /// tonemapping and procedural LUT grade fold in here via
    /// StageGraphicsProfiles.PostMergeFor (tier + stage); AdvancedPostFxPass
    /// is superseded and disabled on sight so grades never stack.
    /// Stage grade + weather resolve from the selected stage id; speed and
    /// nitro state come from the chase target. Degrades to a straight blit
    /// (then to nothing) if the shader is unavailable, and never touches
    /// physics, UI or world state. Overlay-canvas HUD is unaffected because
    /// OnRenderImage only processes the camera image.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class AfareetPostFxPass : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private const string StagesKey = "afareet.stages.v1";

        private static string stageIdOverride;
        private static float speedLineBurst;
        private static Color flashColor;
        private static float flashAmount;

        /// <summary>Weather currently in effect (read by rain/spray/cone passes).</summary>
        public static AfareetWeather CurrentWeather { get; private set; } = AfareetWeather.Dry;

        /// <summary>Stage the grade is resolved for.</summary>
        public static string CurrentStageId { get; private set; } = PostFxPolicy.CairoNightId;

        /// <summary>Integrator hook: pin the stage instead of reading prefs.</summary>
        public static void SetStageId(string stageId) =>
            stageIdOverride = string.IsNullOrWhiteSpace(stageId)
                ? null
                : PostFxPolicy.NormalizeStageId(stageId);

        /// <summary>Near-miss / boost burst of speed lines (0..1).</summary>
        public static void BurstSpeedLines(float amount01) =>
            speedLineBurst = Mathf.Max(speedLineBurst, Mathf.Clamp01(amount01));

        /// <summary>Brief edge flash, e.g. impact gold or near-miss cyan.</summary>
        public static void Flash(Color color, float amount01)
        {
            flashColor = color;
            flashAmount = Mathf.Max(flashAmount, Mathf.Clamp01(amount01));
        }

        private Camera racingCamera;
        private Material material;
        private ArcadeCarController car;
        private float nitroBlend;
        private float resolveTimer;
        private float nextCarScan;
        private StageGrade grade;
        private PostFxBudget budget;
        private AdvancedPostMerge advancedMerge;
        private Texture2D lut;
        private bool logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<Installer>() != null) return;
            var host = new GameObject("AFAREET POST FX INSTALLER");
            DontDestroyOnLoad(host);
            host.AddComponent<Installer>();
        }

        private void Awake()
        {
            racingCamera = GetComponent<Camera>();
            // Neon-night wave: GradePerf grade shader (same pass
            // indices/uniforms, shoulder ACES + split-tone). Fall
            // back to the legacy shader if the resource is missing
            // so post never disappears entirely.
            var shader = Resources.Load<Shader>(
                             GradePerfMaterialBinder.ShaderResourcePath)
                         ?? Resources.Load<Shader>("AfareetPostFx");
            if (shader != null)
                material = new Material(shader) { name = "AFAREET_POSTFX", hideFlags = HideFlags.HideAndDontSave };
            // Single-owner guard: the superseded advanced chain must
            // never run alongside this one.
            var legacy = GetComponent<AdvancedPostFxPass>();
            if (legacy != null) legacy.enabled = false;
            ResolveStageAndBudget();
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (lut != null) Destroy(lut);
        }

        private void Update()
        {
            // Re-resolve once a second: stage select, quality override and
            // reduced-motion can all change between menu and race.
            resolveTimer -= Time.unscaledDeltaTime;
            if (resolveTimer <= 0f)
            {
                resolveTimer = 1f;
                ResolveStageAndBudget();
            }

            if (car == null && Time.unscaledTime >= nextCarScan)
            {
                nextCarScan = Time.unscaledTime + 0.25f;
                var chase = GetComponent<ChaseCamera>();
                if (chase != null && chase.Target != null)
                    car = chase.Target.GetComponent<ArcadeCarController>();
            }

            var nitro = car != null && car.NitroActive && car.NitroEnergy > 0f;
            nitroBlend = Mathf.MoveTowards(nitroBlend, nitro ? 1f : 0f,
                Time.unscaledDeltaTime * (nitro ? 3.2f : 1.8f));
            speedLineBurst = Mathf.MoveTowards(speedLineBurst, 0f, Time.unscaledDeltaTime * 1.4f);
            flashAmount = Mathf.MoveTowards(flashAmount, 0f, Time.unscaledDeltaTime * 2.6f);
        }

        private void ResolveStageAndBudget()
        {
            CurrentStageId = stageIdOverride ??
                PostFxPolicy.ParseSelectedStageId(PlayerPrefs.GetString(StagesKey, string.Empty));
            CurrentWeather = PostFxPolicy.ResolveWeather(
                CurrentStageId, AfareetPostFxQualityHooks.WeatherOverride);
            grade = PostFxPolicy.GradeForStage(CurrentStageId);
            advancedMerge = StageGraphicsProfiles.PostMergeFor(
                MobileRenderQualityController.CurrentTier, CurrentStageId);

            // Tier truth is the quality controller (auto-detect +
            // pause settings), via QualityTierBridge.
            budget = PostFxPolicy.BudgetForTier(QualityTierBridge.VfxTier, ReducedMotion);

            if (racingCamera != null)
            {
                // HDR lets emissive lamps/neon (emission up to ~3.4) bloom
                // properly; Low stays LDR single-pass. MSAA stays on so the
                // quality controller's antiAliasing still applies.
                racingCamera.allowHDR = budget.Hdr &&
                    AfareetPostFxQualityHooks.Enabled &&
                    QualityTierBridge.PostEnabledByTier;
                racingCamera.allowMSAA = true;
            }

            if (!logged)
            {
                logged = true;
                Debug.Log(
                    "AFAREET_POSTFX_ACTIVE stage=" + CurrentStageId +
                    " weather=" + CurrentWeather +
                    " passes=" + budget.FullScreenPasses +
                    " bloom=" + budget.BloomEnabled +
                    " hdr=" + budget.Hdr + " verified=false");
            }
        }

        private static bool ReducedMotion => PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (material == null || !AfareetPostFxQualityHooks.Enabled ||
                !QualityTierBridge.PostEnabledByTier)
            {
                Graphics.Blit(source, destination);
                return;
            }

            var speedKph = car != null ? car.SpeedKph : 0f;
            var nitro = car != null && car.NitroActive;
            PostFxPolicy.WeatherGradeModifiers(CurrentWeather,
                out var exposureScale, out var saturationScale,
                out var bloomScale, out var thresholdOffset, out var blueTint);

            // GradePerf fold-in is the single grade owner: absolute
            // per-stage/tier values, weather deltas scaled on top.
            // Do NOT stack PostFxPolicy.GradeForStage or
            // StageGraphicsProfiles.PostMergeFor under it (that was
            // the washed-gamma defect). grade/advancedMerge fields
            // remain resolved for bloom tint + diagnostics only.
            // guardrailStep 0 until FpsGuardrailPolicy is ticked by
            // the quality controller (deferred merge point, see
            // docs/graphics/CONCEPT_100_ACCEPTANCE.md).
            var foldIn = NightGradePolicy.FoldInFor(
                MobileRenderQualityController.CurrentTier, CurrentStageId,
                ReducedMotion,
                PlayerPrefs.GetInt(NightGradePolicy.GrainEnabledKey, 1) == 1);
            GradePerfMaterialBinder.Apply(material, foldIn,
                exposureScale, saturationScale, bloomScale, blueTint,
                nitroBlend, guardrailStep: 0);

            RenderTexture bloom = null;
            if (budget.BloomEnabled && AfareetPostFxQualityHooks.BloomEnabled)
                bloom = RenderBloom(source, thresholdOffset);

            material.SetTexture("_BloomTex", bloom != null ? bloom : Texture2D.blackTexture);
            if (bloom == null)
                material.SetFloat("_BloomIntensity", 0f);
            material.SetColor("_BloomTint", new Color(grade.BloomR, grade.BloomG, grade.BloomB, 1f));
            var speedLines = budget.SpeedLines && AfareetPostFxQualityHooks.SpeedLinesEnabled
                ? PostFxPolicy.SpeedLineIntensity(speedKph, nitro, ReducedMotion, speedLineBurst)
                : 0f;
            material.SetFloat("_SpeedLines", speedLines);
            material.SetColor("_SpeedLineColor", Color.Lerp(
                new Color(0.65f, 0.85f, 1f), new Color(0.35f, 0.95f, 1f), nitroBlend));
            // _Grain/_AcesAmount/_LutAmount/_LutTex are set by the
            // GradePerf binder above (per-stage cached LUT).
            material.SetColor("_Flash", new Color(flashColor.r, flashColor.g, flashColor.b, flashAmount));
            material.SetFloat("_Aspect",
                source.height > 0 ? (float)source.width / source.height : 1.777f);

            Graphics.Blit(source, destination, material, 2);
            if (bloom != null) RenderTexture.ReleaseTemporary(bloom);
        }

        private RenderTexture RenderBloom(RenderTexture source, float thresholdOffset)
        {
            var format = source.format;
            var width = Mathf.Max(16, source.width / budget.BloomDivisor);
            var height = Mathf.Max(16, source.height / budget.BloomDivisor);

            // Threshold was set absolute by the GradePerf binder;
            // weather offset still applies. Soft knee is the one
            // NeonNight bloom value consumed here (threshold and
            // intensity stay GradePerf-owned, single post owner).
            material.SetFloat("_Threshold",
                Mathf.Max(0.15f,
                    material.GetFloat("_Threshold") + thresholdOffset));
            material.SetFloat("_SoftKnee",
                NeonNightBootstrap.Current.BloomSoftKnee);

            var current = RenderTexture.GetTemporary(width, height, 0, format);
            current.filterMode = FilterMode.Bilinear;
            Graphics.Blit(source, current, material, 0);

            // Blur pyramid: each iteration halves resolution once (High:
            // 1/2 -> 1/4), widening the glow without extra large passes.
            for (var iteration = 0; iteration < budget.BlurIterations; iteration++)
            {
                var nextWidth = iteration == 0 ? width : Mathf.Max(16, width / 2);
                var nextHeight = iteration == 0 ? height : Mathf.Max(16, height / 2);
                var blurred = RenderTexture.GetTemporary(nextWidth, nextHeight, 0, format);
                blurred.filterMode = FilterMode.Bilinear;
                material.SetVector("_BlurDir", new Vector4(1.6f, 0f, 0f, 0f));
                Graphics.Blit(current, blurred, material, 1);
                RenderTexture.ReleaseTemporary(current);
                current = RenderTexture.GetTemporary(nextWidth, nextHeight, 0, format);
                current.filterMode = FilterMode.Bilinear;
                material.SetVector("_BlurDir", new Vector4(0f, 1.6f, 0f, 0f));
                Graphics.Blit(blurred, current, material, 1);
                RenderTexture.ReleaseTemporary(blurred);
                width = nextWidth;
                height = nextHeight;
            }

            return current;
        }

        private sealed class Installer : MonoBehaviour
        {
            private float nextScan;

            private void Update()
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    if (!camera.CompareTag("MainCamera")) continue;
                    if (camera.GetComponent<AfareetPostFxPass>() == null)
                        camera.gameObject.AddComponent<AfareetPostFxPass>();
                    if (camera.GetComponent<ChaseCamera>() != null &&
                        camera.GetComponent<CameraFeelPass>() == null)
                        camera.gameObject.AddComponent<CameraFeelPass>();
                }
            }
        }
    }
}
