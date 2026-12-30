using System;
using System.Collections.Generic;
using Afareet.Rendering.GradePerf;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Afareet.Rendering
{
    /// <summary>
    /// Owns runtime quality: device auto-classification (DeviceTierPolicy),
    /// persisted manual override + 30/60 FPS target (QualitySettingsService),
    /// dynamic resolution and frame-time tier guardrails
    /// (DynamicResolutionPolicy). Other systems consume
    /// <see cref="CurrentBudget"/> / <see cref="TierChanged"/> only — see
    /// docs/performance/QUALITY_TIER_CONTRACT.md.
    /// Guardrail tier steps happen in Auto mode only, never above the
    /// auto-detected ceiling, and reset when the player changes settings.
    /// </summary>
    public sealed class MobileRenderQualityController : MonoBehaviour
    {
        private MobileRenderQualityConfig config;
        private MobileRenderProfile activeProfile;
        private DynamicResolutionPolicy dynamicResolution;
        private MobileRenderTier autoCeilingTier = MobileRenderTier.Mid;
        private bool manualOverride;
        private readonly Dictionary<ulong, float> authoredFarClipByCameraId = new();

        // FPS guardrail ladder state (FpsGuardrailPolicy): windowed p95
        // frame time, evaluated at 2 Hz. Consumers read GuardrailStep
        // (post grain/CA shed, volumetric trim) or the
        // _AfareetGuardrailStep shader global.
        private readonly float[] frameMsWindow = new float[120];
        private readonly float[] frameMsSorted = new float[120];
        private int frameMsCount;
        private int frameMsIndex;
        private float guardrailEvalTimer;
        private float secondsOverBudget;
        private float secondsWithHeadroom;
        private float secondsSinceGuardrailStep = 999f;

        public static MobileRenderTier CurrentTier { get; private set; } = MobileRenderTier.Mid;
        /// <summary>True after the first auto/manual tier has been applied.
        /// Consumers that gate on the budget (post) treat pre-apply as
        /// the Mid default instead of the zero-valued budget struct.</summary>
        public static bool HasAppliedTier { get; private set; }
        public static QualityTierBudget CurrentBudget { get; private set; }
        public static float CurrentRenderScale { get; private set; } = 1f;
        /// <summary>Tier Auto picked for this device (the guardrail
        /// ceiling), for the settings screen's "Auto (Medium)" label.</summary>
        public static MobileRenderTier AutoCeilingTier { get; private set; } =
            MobileRenderTier.Mid;
        /// <summary>Signals auto-detect saw, for the settings summary.</summary>
        public static DeviceCapabilitySnapshot DetectedDevice { get; private set; }
        public static DeviceTierReason AutoDecisionReason { get; private set; }
        /// <summary>Current FpsGuardrailPolicy ladder step (0 = full
        /// quality). AfareetPostFxPass feeds it to the grade binder.</summary>
        public static int GuardrailStep { get; private set; }
        public static event Action<QualityTierBudget> TierChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<MobileRenderQualityController>() != null) return;
            var host = new GameObject("AFAREET BUILT-IN RENDER QUALITY");
            DontDestroyOnLoad(host);
            host.AddComponent<MobileRenderQualityController>();
        }

        /// <summary>Legacy QA hook: forces a tier via the old prefs key.</summary>
        public static void SetQaOverride(MobileRenderTier? tier)
        {
            if (tier.HasValue)
                PlayerPrefs.SetString(MobileRenderQualityPolicy.OverridePlayerPrefsKey, tier.Value.ToString().ToLowerInvariant());
            else
                PlayerPrefs.DeleteKey(MobileRenderQualityPolicy.OverridePlayerPrefsKey);
            PlayerPrefs.Save();
            ReloadFromSettings();
        }

        /// <summary>
        /// Bootstrap activation point: guarantee the device tier is
        /// auto-detected and applied before the stage-select screen /
        /// first stage build read it, regardless of AfterSceneLoad /
        /// Start ordering between the self-installing passes.
        /// </summary>
        public static void EnsureBootedAndApplied()
        {
            var controller = FindFirstObjectByType<MobileRenderQualityController>();
            if (controller == null)
            {
                var host = new GameObject("AFAREET BUILT-IN RENDER QUALITY");
                DontDestroyOnLoad(host);
                controller = host.AddComponent<MobileRenderQualityController>();
            }
            if (!HasAppliedTier)
                controller.LoadSelectAndApply();
        }

        public static void ReloadFromSettings()
        {
            var controller = FindFirstObjectByType<MobileRenderQualityController>();
            if (controller != null) controller.LoadSelectAndApply();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
        private void Start() => LoadSelectAndApply();

        private void OnApplicationFocus(bool focused)
        {
            if (focused && activeProfile != null) Apply(CurrentTier, activeProfile, resetDynamicResolution: false);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (activeProfile != null) ConfigureCameras(activeProfile);
            // Streaming/shader-compile hitches after a load must not
            // accumulate toward a tier step down.
            dynamicResolution?.BeginGracePeriod();
        }

        private void Update()
        {
            if (dynamicResolution == null || activeProfile == null) return;
            using (AfareetPerfMarkers.QualityTick.Auto())
            {
                var action = dynamicResolution.Tick(
                    Time.unscaledDeltaTime * 1000f, Time.unscaledDeltaTime);
                switch (action)
                {
                    case DynamicResolutionAction.ScaleChanged:
                        CurrentRenderScale = dynamicResolution.CurrentScale;
                        ScalableBufferManager.ResizeBuffers(CurrentRenderScale, CurrentRenderScale);
                        break;
                    case DynamicResolutionAction.StepTierDown:
                        if (!manualOverride && CurrentTier > MobileRenderTier.Low)
                            StepTier(CurrentTier - 1);
                        break;
                    case DynamicResolutionAction.StepTierUp:
                        if (!manualOverride && CurrentTier < autoCeilingTier)
                            StepTier(CurrentTier + 1);
                        break;
                }
            }
            TickFpsGuardrail(Time.unscaledDeltaTime);
        }

        /// <summary>Activates the deferred FpsGuardrailPolicy: tracks
        /// p95 frame time against the player's 30/60 target and walks
        /// the shed ladder (grain/CA, bloom, reflections, volumetrics,
        /// underglow) before escalating to a tier step-down. Manual
        /// tier override still sheds post cost but never steps tier.</summary>
        private void TickFpsGuardrail(float deltaSeconds)
        {
            if (!(deltaSeconds > 0f)) return;
            frameMsWindow[frameMsIndex] =
                Mathf.Min(deltaSeconds * 1000f, 250f);
            frameMsIndex = (frameMsIndex + 1) % frameMsWindow.Length;
            if (frameMsCount < frameMsWindow.Length) frameMsCount++;
            secondsSinceGuardrailStep += deltaSeconds;
            guardrailEvalTimer -= deltaSeconds;
            if (guardrailEvalTimer > 0f || frameMsCount < 30) return;
            guardrailEvalTimer = 0.5f;

            Array.Copy(frameMsWindow, frameMsSorted, frameMsCount);
            Array.Sort(frameMsSorted, 0, frameMsCount);
            var p95 = frameMsSorted[Mathf.Min(frameMsCount - 1,
                (int)(frameMsCount * 0.95f))];
            var targetFps = EffectiveTargetFps(activeProfile) == 60 ? 60 : 30;
            var budgetMs = FpsGuardrailPolicy.FrameBudgetMs(targetFps);
            secondsOverBudget = p95 > budgetMs * FpsGuardrailPolicy.DegradeRatio
                ? secondsOverBudget + 0.5f : 0f;
            secondsWithHeadroom = p95 < budgetMs * FpsGuardrailPolicy.RecoverRatio
                ? secondsWithHeadroom + 0.5f : 0f;

            var action = FpsGuardrailPolicy.Evaluate(p95, targetFps,
                GuardrailStep, secondsOverBudget, secondsWithHeadroom,
                secondsSinceGuardrailStep);
            switch (action)
            {
                case GuardrailAction.DegradeStep:
                    SetGuardrailStep(GuardrailStep + 1, p95, targetFps);
                    break;
                case GuardrailAction.RecoverStep:
                    SetGuardrailStep(GuardrailStep - 1, p95, targetFps);
                    break;
                case GuardrailAction.EscalateToTierStep:
                    SetGuardrailStep(0, p95, targetFps);
                    if (!manualOverride && CurrentTier > MobileRenderTier.Low)
                        StepTier(CurrentTier - 1);
                    break;
            }
        }

        private void SetGuardrailStep(int step, float p95Ms, int targetFps)
        {
            GuardrailStep = Mathf.Clamp(step, 0, FpsGuardrailPolicy.MaxStep);
            secondsSinceGuardrailStep = 0f;
            secondsOverBudget = 0f;
            secondsWithHeadroom = 0f;
            Shader.SetGlobalFloat("_AfareetGuardrailStep", GuardrailStep);
            Debug.Log("AFAREET_FPS_GUARDRAIL step=" + GuardrailStep +
                " p95Ms=" + p95Ms.ToString("0.0") +
                " targetFps=" + targetFps + " tier=" + CurrentTier +
                " verified=false");
        }

        private void StepTier(MobileRenderTier tier)
        {
            using (AfareetPerfMarkers.QualityTierStep.Auto())
            {
                Debug.Log($"AFAREET_RENDER_QUALITY guardrail step {CurrentTier} -> {tier}");
                CurrentTier = tier;
                activeProfile = config.Profile(tier);
                Apply(tier, activeProfile, resetDynamicResolution: true);
            }
        }

        private void LoadSelectAndApply()
        {
            var asset = Resources.Load<TextAsset>(MobileRenderQualityPolicy.ResourcePath);
            if (asset == null)
                throw new MissingReferenceException($"Required render-quality config is missing at Resources/{MobileRenderQualityPolicy.ResourcePath}.json");

            config = JsonUtility.FromJson<MobileRenderQualityConfig>(asset.text);
            MobileRenderQualityPolicy.ValidateConfig(config);

            // Convergence keep-both: the defect wave's DeviceTierPolicy
            // (retuned thresholds, settings summary + reason) AND the
            // neon wave's AutoTierSuggestionPolicy (RAM-class + GPU
            // family scoring) both run; the Auto ceiling is the HIGHER
            // of the two so neither heuristic can hard-floor a capable
            // device to Low on its own. The FPS guardrails below
            // (dynamic resolution + guardrail ladder) step down at
            // runtime if the ceiling was optimistic.
            DetectedDevice = new DeviceCapabilitySnapshot(
                SystemInfo.graphicsDeviceName,
                SystemInfo.systemMemorySize,
                SystemInfo.graphicsMemorySize,
                SystemInfo.graphicsShaderLevel,
                Screen.width,
                Screen.height,
                (int)Math.Round(Screen.currentResolution.refreshRateRatio.value));
            var decision = DeviceTierPolicy.Classify(
                config.selection, DetectedDevice);
            var suggestion = AutoTierSuggestionPolicy.Suggest(
                SystemInfo.graphicsDeviceName,
                SystemInfo.systemMemorySize,
                SystemInfo.graphicsMemorySize,
                SystemInfo.graphicsShaderLevel,
                SystemInfo.processorCount);
            autoCeilingTier = decision.Tier >= suggestion.Tier
                ? decision.Tier : suggestion.Tier;
            AutoCeilingTier = autoCeilingTier;
            AutoDecisionReason = decision.Reason;
            Debug.Log(suggestion.ToLogLine(
                SystemInfo.graphicsDeviceName,
                SystemInfo.systemMemorySize,
                SystemInfo.graphicsShaderLevel) +
                " deviceTier=" + decision.Tier +
                " ceiling=" + autoCeilingTier);

            // Precedence: legacy QA override > settings manual tier > auto.
            var qaOverride = PlayerPrefs.GetString(MobileRenderQualityPolicy.OverridePlayerPrefsKey, string.Empty);
            if (MobileRenderQualityPolicy.TryParseOverride(qaOverride, out var forcedTier))
            {
                CurrentTier = forcedTier;
                manualOverride = true;
            }
            else if (QualitySettingsService.ManualTier.HasValue)
            {
                CurrentTier = QualitySettingsService.ManualTier.Value;
                manualOverride = true;
            }
            else
            {
                CurrentTier = autoCeilingTier;
                manualOverride = false;
            }

            // Settings/tier change restarts the guardrail ladder and
            // its p95 window (stale hitches must not shed quality).
            GuardrailStep = 0;
            frameMsCount = 0;
            frameMsIndex = 0;
            secondsOverBudget = 0f;
            secondsWithHeadroom = 0f;
            secondsSinceGuardrailStep = 999f;
            Shader.SetGlobalFloat("_AfareetGuardrailStep", 0f);

            activeProfile = config.Profile(CurrentTier);
            Apply(CurrentTier, activeProfile, resetDynamicResolution: true);
        }

        private int EffectiveTargetFps(MobileRenderProfile profile)
        {
            var fpsOverride = QualitySettingsService.FpsTargetOverride;
            return fpsOverride == 30 || fpsOverride == 60 ? fpsOverride : profile.targetFps;
        }

        private void Apply(MobileRenderTier tier, MobileRenderProfile profile, bool resetDynamicResolution)
        {
            using (AfareetPerfMarkers.QualityApply.Auto())
            {
                var targetFps = EffectiveTargetFps(profile);
                Application.targetFrameRate = targetFps;
                QualitySettings.vSyncCount = 0;
                QualitySettings.pixelLightCount = profile.pixelLightCount;
                QualitySettings.shadowDistance = profile.shadowDistanceMeters;
                QualitySettings.shadows = profile.shadowDistanceMeters <= 0f
                    ? ShadowQuality.Disable
                    : profile.softShadows ? ShadowQuality.All : ShadowQuality.HardOnly;
                QualitySettings.shadowCascades = profile.shadowCascades;
                QualitySettings.shadowResolution = (ShadowResolution)profile.shadowResolution;
                QualitySettings.antiAliasing = profile.antiAliasing;
                QualitySettings.anisotropicFiltering = (AnisotropicFiltering)profile.anisotropicMode;
                QualitySettings.lodBias = profile.lodBias;
                QualitySettings.maximumLODLevel = profile.maximumLodLevel;
                QualitySettings.softParticles = profile.softParticles;
                QualitySettings.realtimeReflectionProbes = profile.realtimeReflectionProbes;
                Shader.globalMaximumLOD = profile.shaderMaximumLod;

                // v1 configs carry no DRS floor: hold the authored scale.
                var minScale = profile.minRenderScale > 0f ? profile.minRenderScale : profile.renderScale;
                if (dynamicResolution == null)
                    dynamicResolution = new DynamicResolutionPolicy(
                        targetFps, profile.renderScale, minScale, profile.renderScale);
                else
                    dynamicResolution.Configure(targetFps, minScale, profile.renderScale);
                if (resetDynamicResolution)
                    dynamicResolution.ResetForTier(profile.renderScale);
                CurrentRenderScale = dynamicResolution.CurrentScale;
                ScalableBufferManager.ResizeBuffers(CurrentRenderScale, CurrentRenderScale);
                ConfigureCameras(profile);

                CurrentBudget = new QualityTierBudget(tier, profile, targetFps);
                HasAppliedTier = true;
                TierChanged?.Invoke(CurrentBudget);

                Debug.Log(
                    $"AFAREET_RENDER_QUALITY tier={tier} autoCeiling={autoCeilingTier} reason={AutoDecisionReason} " +
                    $"gpu=\"{DetectedDevice.GraphicsDeviceName}\" ramMb={DetectedDevice.SystemMemoryMb} " +
                    $"refreshHz={DetectedDevice.RefreshRateHz} manual={manualOverride} " +
                    $"fps={targetFps} scale={CurrentRenderScale:0.00}..{profile.renderScale:0.00} " +
                    $"lights={profile.pixelLightCount}+{profile.vertexLightBudget}v shadows={profile.shadowDistanceMeters:0}m " +
                    $"aa={profile.antiAliasing} lodBias={profile.lodBias:0.00} env={profile.envDetailDistanceMeters:0}m " +
                    $"traffic={profile.maxTrafficVehicles} particles={profile.maxParticles} post={profile.postProcessingEnabled}");
            }
        }

        private void ConfigureCameras(MobileRenderProfile profile)
        {
            foreach (var camera in Camera.allCameras)
            {
                if (camera == null) continue;
                camera.allowDynamicResolution = true;
                // Env-detail ceiling as far clip, restored from the authored
                // value when the tier steps back up.
                var id = EntityId.ToULong(camera.GetEntityId());
                if (!authoredFarClipByCameraId.TryGetValue(id, out var authoredFar))
                {
                    authoredFar = camera.farClipPlane;
                    authoredFarClipByCameraId[id] = authoredFar;
                }
                camera.farClipPlane = profile.envDetailDistanceMeters > 0f
                    ? Math.Min(authoredFar, profile.envDetailDistanceMeters)
                    : authoredFar;
            }
        }
    }
}
