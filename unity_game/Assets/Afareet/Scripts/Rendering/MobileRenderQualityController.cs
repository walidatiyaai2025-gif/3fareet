using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;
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
        // Session guardrails (never persisted): thermal/memory/hitch
        // pressure can cap FPS at 30 even in manual mode; the persisted
        // tier/FPS choices themselves are never rewritten.
        private bool frameRateCapped30;
        private string frameRateCapReason = string.Empty;
        private ThermalResponse lastThermalResponse;
        private bool thermalBlocksTierUp;
        private bool thermalApiUnavailable;
        private float ceilingPollSeconds;
        private int memoryOverCeilingPolls;
        private int lastCameraCount = -1;
        private MobileRenderTier lastNotifiedTier;
        private int lastNotifiedFps = -1;
        private readonly Dictionary<ulong, float> authoredFarClipByCameraId = new();

        public static MobileRenderTier CurrentTier { get; private set; } = MobileRenderTier.Mid;
        /// <summary>True after the first auto/manual tier has been applied.
        /// Consumers that gate on the budget (post) treat pre-apply as
        /// the Mid default instead of the zero-valued budget struct.</summary>
        public static bool HasAppliedTier { get; private set; }
        public static QualityTierBudget CurrentBudget { get; private set; }
        public static float CurrentRenderScale { get; private set; } = 1f;
        public static ThermalState CurrentThermalState { get; private set; } = ThermalState.Unknown;
        /// <summary>>50 ms frames after warm-up at the current tier.</summary>
        public static int HitchFrameCount { get; private set; }
        public static float WorstFrameMs { get; private set; }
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
        }

        private void Update()
        {
            if (dynamicResolution == null || activeProfile == null) return;
            // Cameras spawned after Apply (race rig) still get dynamic
            // resolution + env far-clip; count check avoids the
            // per-frame Camera.allCameras allocation.
            if (Camera.allCamerasCount != lastCameraCount)
                ConfigureCameras(activeProfile);
            ceilingPollSeconds += Time.unscaledDeltaTime;
            if (ceilingPollSeconds >= 5f)
            {
                ceilingPollSeconds = 0f;
                PollCeilings();
            }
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
                        else
                            // Manual tier (or already Low): honour the
                            // tier choice, shed frame rate instead of
                            // sitting pinned at the scale floor.
                            SetFrameRateCap30(true, "frame-guard");
                        break;
                    case DynamicResolutionAction.StepTierUp:
                        if (!manualOverride && !thermalBlocksTierUp &&
                            CurrentTier < autoCeilingTier)
                            StepTier(CurrentTier + 1);
                        break;
                }
                HitchFrameCount = dynamicResolution.HitchFrameCount;
                WorstFrameMs = dynamicResolution.WorstFrameMs;
            }
        }

        private void SetFrameRateCap30(bool capped, string reason)
        {
            if (frameRateCapped30 == capped) return;
            frameRateCapped30 = capped;
            frameRateCapReason = capped ? reason : string.Empty;
            Debug.Log($"AFAREET_RENDER_QUALITY fpsCap30={capped} reason={reason} tier={CurrentTier}");
            if (activeProfile != null)
                Apply(CurrentTier, activeProfile, resetDynamicResolution: false);
        }

        /// <summary>5 s poll (never per-frame): Android thermal status +
        /// reserved memory vs the tier ceiling. Responses are session
        /// guardrails only; persisted settings are untouched.</summary>
        private void PollCeilings()
        {
            CurrentThermalState = ReadThermalState();
            var response = QualityCeilings.ResponseFor(CurrentThermalState);
            thermalBlocksTierUp = response != ThermalResponse.None;
            // Act once per worsening step, not every poll: Serious steps
            // down once; only escalation to Critical acts again.
            var actOnThermal = response > lastThermalResponse;
            if (response != lastThermalResponse &&
                (actOnThermal || response == ThermalResponse.None))
                lastThermalResponse = response;
            switch (actOnThermal ? response : ThermalResponse.None)
            {
                case ThermalResponse.ForceLow30:
                    if (!manualOverride && CurrentTier > MobileRenderTier.Low)
                        StepTier(MobileRenderTier.Low);
                    SetFrameRateCap30(true, "thermal-critical");
                    break;
                case ThermalResponse.StepDownOrCapFps:
                    if (!manualOverride && CurrentTier > MobileRenderTier.Low)
                        StepTier(CurrentTier - 1);
                    else
                        SetFrameRateCap30(true, "thermal-serious");
                    break;
                case ThermalResponse.None:
                    if (CurrentThermalState == ThermalState.Nominal &&
                        frameRateCapReason.StartsWith("thermal", StringComparison.Ordinal))
                        SetFrameRateCap30(false, "thermal-recovered");
                    break;
            }

            var reservedMb = Profiler.GetTotalReservedMemoryLong() / (1024L * 1024L);
            var ceilingMb = QualityCeilings.MemoryCeilingMb(CurrentTier);
            if (reservedMb > ceilingMb)
            {
                if (++memoryOverCeilingPolls >= 2)
                {
                    memoryOverCeilingPolls = 0;
                    Debug.Log(
                        $"AFAREET_RENDER_QUALITY memory reserved={reservedMb}MB " +
                        $"ceiling={ceilingMb}MB tier={CurrentTier}");
                    if (!manualOverride && CurrentTier > MobileRenderTier.Low)
                        StepTier(CurrentTier - 1);
                    else
                        SetFrameRateCap30(true, "memory-ceiling");
                }
            }
            else memoryOverCeilingPolls = 0;
        }

        private ThermalState ReadThermalState()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (thermalApiUnavailable) return ThermalState.Unknown;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var power = activity.Call<AndroidJavaObject>("getSystemService", "power");
                // PowerManager thermal status: 0 none, 1 light, 2 moderate,
                // 3 severe, 4+ critical/emergency/shutdown (API 29+).
                return power.Call<int>("getCurrentThermalStatus") switch
                {
                    0 => ThermalState.Nominal,
                    1 or 2 => ThermalState.Fair,
                    3 => ThermalState.Serious,
                    _ => ThermalState.Critical
                };
            }
            catch (Exception)
            {
                thermalApiUnavailable = true;
                return ThermalState.Unknown;
            }
#else
            return ThermalState.Unknown;
#endif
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

            autoCeilingTier = DeviceTierPolicy.Classify(
                config.selection,
                SystemInfo.graphicsDeviceName,
                SystemInfo.systemMemorySize,
                SystemInfo.graphicsMemorySize,
                SystemInfo.graphicsShaderLevel);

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

            frameRateCapped30 = false;
            memoryOverCeilingPolls = 0;
            activeProfile = config.Profile(CurrentTier);
            Apply(CurrentTier, activeProfile, resetDynamicResolution: true);
        }

        private int EffectiveTargetFps(MobileRenderProfile profile) =>
            frameRateCapped30
                ? 30
                : MobileRenderQualityPolicy.EffectiveFps(
                    profile.targetFps, QualitySettingsService.FpsTargetOverride);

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
                QualitySettings.globalTextureMipmapLimit =
                    QualityCeilings.TextureMipmapLimit(tier);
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
                if (resetDynamicResolution || tier != lastNotifiedTier ||
                    targetFps != lastNotifiedFps)
                {
                    lastNotifiedTier = tier;
                    lastNotifiedFps = targetFps;
                    TierChanged?.Invoke(CurrentBudget);
                }

                Debug.Log(
                    $"AFAREET_RENDER_QUALITY tier={tier} autoCeiling={autoCeilingTier} manual={manualOverride} " +
                    $"fps={targetFps} scale={CurrentRenderScale:0.00}..{profile.renderScale:0.00} " +
                    $"lights={profile.pixelLightCount}+{profile.vertexLightBudget}v shadows={profile.shadowDistanceMeters:0}m " +
                    $"aa={profile.antiAliasing} lodBias={profile.lodBias:0.00} env={profile.envDetailDistanceMeters:0}m " +
                    $"traffic={profile.maxTrafficVehicles} particles={profile.maxParticles} post={profile.postProcessingEnabled} " +
                    $"texMip={QualityCeilings.TextureMipmapLimit(tier)} refl={profile.realtimeReflectionProbes} " +
                    $"memCeiling={QualityCeilings.MemoryCeilingMb(tier)}MB thermal={CurrentThermalState}");
            }
        }

        private void ConfigureCameras(MobileRenderProfile profile)
        {
            lastCameraCount = Camera.allCamerasCount;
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
