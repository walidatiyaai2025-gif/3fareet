using System;
using System.Collections.Generic;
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
            autoCeilingTier = decision.Tier;
            AutoCeilingTier = decision.Tier;
            AutoDecisionReason = decision.Reason;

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
