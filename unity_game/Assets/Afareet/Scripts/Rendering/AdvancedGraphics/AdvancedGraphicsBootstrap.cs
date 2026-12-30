using System.Collections;
using UnityEngine;
using Afareet.Rendering.NeonNight;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Self-installing advanced-graphics stack. Reads the tier contract
    /// (MobileRenderQualityController) and re-configures on TierChanged.
    /// Race start calls ClearStageProps() before the stage build (so the
    /// builders' InstancedPropCollector registers into an empty set) and
    /// SetStage(stageId) after it (reflection plane + grade + volumetric
    /// cones around the spawned lamps).
    /// Post has ONE owner: AfareetPostFxPass, which folds in the
    /// advanced bloom scale / ACES / LUT via
    /// StageGraphicsProfiles.PostMergeFor. This bootstrap never installs
    /// AdvancedPostFxPass and disables any stray instance, so the two
    /// chains can never stack.
    /// </summary>
    public sealed class AdvancedGraphicsBootstrap : MonoBehaviour
    {
        private static AdvancedGraphicsBootstrap instance;
        private InstancedPropRenderer instancing;
        private PlanarReflectionPass reflections;
        private VolumetricLightPass volumetrics;
        private string stageId = "cairo_night";

        public static AdvancedGraphicsBootstrap Instance => instance;
        public InstancedPropRenderer Instancing => instancing;
        public PlanarReflectionPass Reflections => reflections;
        public VolumetricLightPass Volumetrics => volumetrics;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (instance != null) return;
            var go = new GameObject("AfareetAdvancedGraphics");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AdvancedGraphicsBootstrap>();
        }

        private void Awake()
        {
            instancing = gameObject.AddComponent<InstancedPropRenderer>();
            reflections = gameObject.AddComponent<PlanarReflectionPass>();
            volumetrics = gameObject.AddComponent<VolumetricLightPass>();
            MobileRenderQualityController.TierChanged += OnTierChanged;
            Apply(MobileRenderQualityController.CurrentTier);
        }

        private void OnDestroy()
        {
            MobileRenderQualityController.TierChanged -= OnTierChanged;
            if (instance == this) instance = null;
        }

        private void OnTierChanged(QualityTierBudget budget) => Apply(budget.Tier);

        /// <summary>Call before a stage build: drops the previous
        /// stage's instanced props so builders register into a clean set.</summary>
        public void ClearStageProps() => instancing.Clear();

        /// <summary>Call at race start, after the stage (and its lamps)
        /// has built: per-stage reflection plane + grade, then volumetric
        /// cones around the practical lights now in the scene.</summary>
        public void SetStage(string id)
        {
            stageId = string.IsNullOrEmpty(id) ? "cairo_night" : id;
            var profile = StageGraphicsProfiles.ForStage(stageId);
            reflections.PlaneY = profile.ReflectionPlaneY;
            Apply(MobileRenderQualityController.CurrentTier);
            volumetrics.Refresh();
            // Some practical lights spawn on a delayed scan (Cairo night
            // lighting); refresh once more so their cones appear too.
            StopAllCoroutines();
            StartCoroutine(RefreshVolumetricsDelayed(stageId));
            Debug.Log(
                "AFAREET_ADVANCED_GRAPHICS_ACTIVE stage=" + stageId +
                " tier=" + MobileRenderQualityController.CurrentTier +
                " planeY=" + profile.ReflectionPlaneY.ToString("0.0") +
                " roadWetness=" + profile.RoadWetness.ToString("0.00") +
                " instancedProps=" + instancing.RegisteredInstances +
                " postOwner=AfareetPostFxPass verified=false");
        }

        private IEnumerator RefreshVolumetricsDelayed(string forStage)
        {
            yield return new WaitForSecondsRealtime(1.2f);
            if (stageId == forStage) volumetrics.Refresh();
        }

        public void Apply(MobileRenderTier tier)
        {
            var settings = AdvancedGraphicsPolicy.ForTier(tier);
            var grade = AdvancedGraphicsPolicy.GradeForStage(stageId);
            // Convergence wiring: per-stage neon volumetric intensity
            // (the _NeonNightVolumetric global's source) scales the
            // tier/grade value — downtown cones breathe, Giza stays
            // thin. TierChanged re-Apply keeps it current.
            var volumetricIntensity = settings.VolumetricIntensity *
                grade.VolumetricIntensity *
                NeonNightBootstrap.Current.VolumetricIntensity;
            instancing.Configure(settings);
            reflections.Configure(new AdvancedGraphicsSettings(
                settings.Instancing, settings.MaxInstancesPerBatch,
                settings.InstanceCullMeters, settings.PbrTextureSize,
                settings.Anisotropy, settings.MipBias,
                settings.PlanarReflections, settings.ReflectionResolutionScale,
                settings.ReflectionStrength * grade.ReflectionStrength,
                settings.Bloom, settings.BloomThreshold, settings.BloomSoftKnee,
                settings.BloomIntensity, settings.BloomMips,
                settings.Volumetrics, settings.MaxVolumetricCones,
                volumetricIntensity,
                settings.ColorGrading, settings.Exposure, settings.Saturation,
                settings.Contrast, settings.FilmGrain));
            volumetrics.Configure(new AdvancedGraphicsSettings(
                settings.Instancing, settings.MaxInstancesPerBatch,
                settings.InstanceCullMeters, settings.PbrTextureSize,
                settings.Anisotropy, settings.MipBias,
                settings.PlanarReflections, settings.ReflectionResolutionScale,
                settings.ReflectionStrength,
                settings.Bloom, settings.BloomThreshold, settings.BloomSoftKnee,
                settings.BloomIntensity, settings.BloomMips,
                settings.Volumetrics, settings.MaxVolumetricCones,
                volumetricIntensity,
                settings.ColorGrading, settings.Exposure, settings.Saturation,
                settings.Contrast, settings.FilmGrain));
            DisableLegacyPost();
        }

        /// <summary>Single-owner post: AfareetPostFxPass owns the chain
        /// and folds in ACES/LUT/bloom scaling. AdvancedPostFxPass is
        /// superseded; disable any stray instance so it cannot stack a
        /// second grade/bloom pass on the camera.</summary>
        private static void DisableLegacyPost()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var legacy = cam.GetComponent<AdvancedPostFxPass>();
            if (legacy != null) legacy.enabled = false;
        }
    }
}
