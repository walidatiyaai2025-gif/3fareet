using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Self-installing advanced-graphics stack. Reads the tier contract
    /// (MobileRenderQualityController) and re-configures on TierChanged.
    /// Stage grade defaults to cairo_night; merge point: call
    /// SetStage(stageId) from stage select / race start.
    /// Post chain installs only if no AfareetPostFxPass exists on the
    /// camera (checked by type name to avoid an asmdef cycle).
    /// </summary>
    public sealed class AdvancedGraphicsBootstrap : MonoBehaviour
    {
        private static AdvancedGraphicsBootstrap instance;
        private InstancedPropRenderer instancing;
        private PlanarReflectionPass reflections;
        private VolumetricLightPass volumetrics;
        private AdvancedPostFxPass post;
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

        public void SetStage(string id)
        {
            stageId = string.IsNullOrEmpty(id) ? "cairo_night" : id;
            Apply(MobileRenderQualityController.CurrentTier);
            volumetrics.Refresh();
        }

        public void Apply(MobileRenderTier tier)
        {
            var settings = AdvancedGraphicsPolicy.ForTier(tier);
            var grade = AdvancedGraphicsPolicy.GradeForStage(stageId);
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
                settings.VolumetricIntensity * grade.VolumetricIntensity,
                settings.ColorGrading, settings.Exposure, settings.Saturation,
                settings.Contrast, settings.FilmGrain));
            volumetrics.Configure(settings);
            EnsurePost(settings, grade);
        }

        private void EnsurePost(AdvancedGraphicsSettings settings, StageGrade grade)
        {
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var component in cam.GetComponents<MonoBehaviour>())
            {
                if (component != null &&
                    component.GetType().Name == "AfareetPostFxPass")
                {
                    // Existing chain owns post; do not stack a second one.
                    if (post != null) post.enabled = false;
                    return;
                }
            }
            if (post == null) post = cam.gameObject.AddComponent<AdvancedPostFxPass>();
            post.Configure(settings, grade);
        }
    }
}
