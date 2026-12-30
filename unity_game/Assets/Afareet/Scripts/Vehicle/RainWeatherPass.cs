using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Rain streaks for AfareetWeather.Rain stages (Ring Road by default, any
    /// stage via the weather hook). One camera-following particle system of
    /// stretched additive billboards; count comes from PostFxPolicy
    /// (Low = 0: wet grade + spray only, no rain overdraw). Wet-road spray
    /// and reflection streaks live in PooledVehicleVfxPass /
    /// HeadlightGlowPass and also run on Wet stages.
    /// </summary>
    public sealed class RainWeatherPass : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private const string RenderQualityOverrideKey = "afareet.render_quality";

        private ParticleSystem rain;
        private float resolveTimer;
        private int maxParticles;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<RainWeatherPass>() != null) return;
            var host = new GameObject("AFAREET RAIN WEATHER PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<RainWeatherPass>();
        }

        private void Awake()
        {
            var material = VfxMaterials.SoftAdditive();
            if (material == null) return;

            var host = new GameObject("Rain Streaks");
            host.transform.SetParent(transform, false);
            rain = host.AddComponent<ParticleSystem>();

            var main = rain.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
            main.startColor = new Color(0.62f, 0.76f, 1f, 0.34f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;

            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(46f, 2f, 46f);

            // Constant downward slant; hero speed adds apparent slant through
            // the stretched-billboard velocity scale.
            var velocity = rain.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-2.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-21f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var emission = rain.emission;
            emission.rateOverTime = 0f;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.material = material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.055f;
            renderer.lengthScale = 1f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void Update()
        {
            if (rain == null) return;

            resolveTimer -= Time.unscaledDeltaTime;
            if (resolveTimer <= 0f)
            {
                resolveTimer = 1f;
                var tier = VehicleVfxBudgetPolicy.TierFromOverride(
                    PlayerPrefs.GetString(RenderQualityOverrideKey, string.Empty),
                    VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(SystemInfo.systemMemorySize));
                var reduced = PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;
                maxParticles = PostFxPolicy.BudgetForTier(tier, reduced).RainMaxParticles;
                var main = rain.main;
                main.maxParticles = Mathf.Max(1, maxParticles);
            }

            var raining = AfareetPostFxPass.CurrentWeather == AfareetWeather.Rain &&
                          maxParticles > 0 && AfareetPostFxQualityHooks.Enabled;
            var emission = rain.emission;
            emission.rateOverTime = raining ? maxParticles * 1.5f : 0f;
            if (raining && !rain.isPlaying) rain.Play();
            if (!raining && rain.isPlaying) rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            var camera = Camera.main;
            if (camera != null && raining)
            {
                // Keep the rain volume centred ahead of the camera so streaks
                // surround the car without a huge emitter.
                var focus = camera.transform.position + camera.transform.forward * 12f;
                rain.transform.position = new Vector3(focus.x, focus.y + 13f, focus.z);
            }
        }
    }
}
