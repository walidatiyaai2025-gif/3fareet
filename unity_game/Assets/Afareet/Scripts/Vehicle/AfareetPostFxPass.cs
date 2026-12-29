using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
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
        private Transform boundTarget;
        private CrashResponseRelay crash;
        private float impactPulse;
        // PlayerPrefs hooks cached at the 1 Hz resolve instead of being
        // re-read (GetInt) every OnRenderImage.
        private bool cachedEnabled = true;
        private bool cachedBloomEnabled = true;
        private bool cachedSpeedLinesEnabled = true;
        private bool cachedReducedMotion;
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
            var shader = Resources.Load<Shader>("AfareetPostFx");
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
            if (crash != null) crash.Impacted -= OnImpact;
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

            if (Time.unscaledTime >= nextCarScan)
            {
                nextCarScan = Time.unscaledTime + 0.25f;
                var chase = GetComponent<ChaseCamera>();
                var target = chase != null ? chase.Target : null;
                if (target != boundTarget || (car == null && target != null) ||
                    (car != null && crash == null))
                {
                    // Hero swapped (respawn/stage rebuild) or relay spawned
                    // late: move the impact binding, never pulse for the
                    // old car. Impact pulse drives impact-only CA (§10).
                    if (crash != null) crash.Impacted -= OnImpact;
                    boundTarget = target;
                    car = target != null
                        ? target.GetComponent<ArcadeCarController>() : null;
                    crash = car != null
                        ? car.GetComponent<CrashResponseRelay>() : null;
                    if (crash != null) crash.Impacted += OnImpact;
                }
            }
            impactPulse = Mathf.MoveTowards(impactPulse, 0f,
                Time.unscaledDeltaTime * 2.2f);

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
            cachedEnabled = AfareetPostFxQualityHooks.Enabled;
            cachedBloomEnabled = AfareetPostFxQualityHooks.BloomEnabled;
            cachedSpeedLinesEnabled = AfareetPostFxQualityHooks.SpeedLinesEnabled;
            cachedReducedMotion = ReducedMotion;
            budget = PostFxPolicy.BudgetForTier(
                QualityTierBridge.VfxTier, cachedReducedMotion);

            if (racingCamera != null)
            {
                // HDR lets emissive lamps/neon (emission up to ~3.4) bloom
                // properly; Low stays LDR single-pass. MSAA stays on so the
                // quality controller's antiAliasing still applies.
                racingCamera.allowHDR = budget.Hdr && cachedEnabled &&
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

        private void OnImpact(float impactSpeed, Vector3 point) =>
            impactPulse = Mathf.Max(impactPulse,
                PostFxPolicy.TraumaForImpact(impactSpeed));

        private static bool ReducedMotion => PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (material == null || !cachedEnabled ||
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

            RenderTexture bloom = null;
            if (budget.BloomEnabled && cachedBloomEnabled)
                bloom = RenderBloom(source,
                    thresholdOffset + advancedMerge.BloomThresholdOffset);

            material.SetTexture("_BloomTex", bloom != null ? bloom : Texture2D.blackTexture);
            material.SetFloat("_BloomIntensity",
                bloom != null
                    ? PostFxPolicy.ControlledBloomIntensity(
                        grade.BloomIntensity * bloomScale *
                        advancedMerge.BloomIntensityScale *
                        (1f + nitroBlend * 0.35f))
                    : 0f);
            material.SetColor("_BloomTint", new Color(grade.BloomR, grade.BloomG, grade.BloomB, 1f));
            material.SetFloat("_Exposure", grade.Exposure * exposureScale);
            material.SetFloat("_Saturation", grade.Saturation * saturationScale);
            material.SetFloat("_Contrast", grade.Contrast);
            material.SetColor("_Tint", new Color(
                grade.TintR, grade.TintG, grade.TintB + blueTint, 1f));
            material.SetColor("_ShadowTint", new Color(grade.ShadowR, grade.ShadowG, grade.ShadowB, 1f));
            material.SetColor("_HighlightTint", new Color(
                grade.HighlightR, grade.HighlightG, grade.HighlightB, 1f));
            material.SetVector("_Vignette", new Vector4(
                PostFxPolicy.VignetteIntensity(grade.VignetteIntensity, nitroBlend),
                grade.VignetteSmoothness, 0f, 0f));
            // §10: CA only on nitro/impact — no constant High fringe.
            material.SetFloat("_ChromaticAberration",
                PostFxPolicy.ChromaticAberrationAmount(
                    budget.ChromaticAberration, cachedReducedMotion,
                    nitroBlend, impactPulse));
            var speedLines = budget.SpeedLines && cachedSpeedLinesEnabled
                ? PostFxPolicy.SpeedLineIntensity(
                    speedKph, nitro, cachedReducedMotion, speedLineBurst)
                : 0f;
            material.SetFloat("_SpeedLines", speedLines);
            // §4/§10: radial (motion) blur at nitro, tier-scaled, RM-gated.
            material.SetFloat("_RadialBlur",
                PostFxPolicy.RadialBlurAmount(
                    budget.RadialBlurScale, cachedReducedMotion,
                    cachedSpeedLinesEnabled, nitroBlend));
            material.SetColor("_SpeedLineColor", Color.Lerp(
                new Color(0.65f, 0.85f, 1f), new Color(0.35f, 0.95f, 1f), nitroBlend));
            material.SetFloat("_Grain",
                budget.Grain ? Mathf.Max(0.016f, advancedMerge.FilmGrain) : 0f);
            material.SetFloat("_AcesAmount", advancedMerge.AcesAmount);
            material.SetFloat("_LutAmount", advancedMerge.LutAmount);
            if (advancedMerge.LutAmount > 0.001f)
            {
                lut ??= AdvancedPostFxPass.CreateLut();
                material.SetTexture("_LutTex", lut);
            }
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

            material.SetFloat("_Threshold",
                Mathf.Max(0.15f, grade.BloomThreshold + thresholdOffset));
            material.SetFloat("_SoftKnee", 0.35f);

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
            private Camera installedCamera;

            private void Update()
            {
                // Cached main camera: once installed, no scene scan until
                // that camera dies / loses the tag (menu -> race swap).
                if (installedCamera != null && installedCamera.enabled &&
                    installedCamera.CompareTag("MainCamera") &&
                    installedCamera.GetComponent<AfareetPostFxPass>() != null &&
                    (installedCamera.GetComponent<ChaseCamera>() == null ||
                     installedCamera.GetComponent<CameraFeelPass>() != null))
                    return;
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                installedCamera = null;
                foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    if (!camera.CompareTag("MainCamera")) continue;
                    if (camera.GetComponent<AfareetPostFxPass>() == null)
                        camera.gameObject.AddComponent<AfareetPostFxPass>();
                    if (camera.GetComponent<ChaseCamera>() != null &&
                        camera.GetComponent<CameraFeelPass>() == null)
                        camera.gameObject.AddComponent<CameraFeelPass>();
                    installedCamera = camera;
                }
            }
        }
    }
}
