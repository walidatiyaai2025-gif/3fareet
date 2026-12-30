using System;
using System.Collections.Generic;
using Afareet.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// Optional rain: textured falling streaks (procedural gradient
    /// texture on stretched billboards — never grey squares), expanding
    /// splash rings on the ground (one dynamic mesh, one draw call) and
    /// a wet-sheen hook for the road/paint shaders. Follows the camera,
    /// honours the tier particle budget, and is a no-op on Low tier or
    /// dry stages. Per-stage default comes from NeonDensityPolicy
    /// (Ring Road = rain, Corniche = wet, no falling rain).
    /// </summary>
    public sealed class NeonRain : MonoBehaviour
    {
        /// <summary>Wet-sheen hook: 0 dry .. 1 soaked. Road/paint owners
        /// may subscribe or read the shader global _AfareetWetnessBoost.</summary>
        public static float WetnessBoost { get; private set; }
        public static event Action<float> WetnessChanged;

        private ParticleSystem streaks;
        private ParticleSystem mist;
        private Vector3 lastCamPos;
        private bool hasLastCamPos;
        private Mesh splashMesh;
        private MeshFilter splashFilter;
        private readonly List<Vector3> ringCentres = new List<Vector3>();
        private readonly List<float> ringAges = new List<float>();
        private NeonWeather weather = NeonWeather.Dry;
        private float groundY;
        private bool hasGroundY;
        private float nextSplash;
        private System.Random rng = new System.Random(12345);

        public NeonWeather Weather => weather;
        public bool IsRaining => weather == NeonWeather.Rain && streaks != null;

        public static NeonRain Attach(Transform parent, string stageId)
        {
            var host = new GameObject("NeonDensity Rain");
            if (parent != null) host.transform.SetParent(parent, false);
            var rain = host.AddComponent<NeonRain>();
            rain.SetWeather(NeonDensityPolicy.WeatherForStage(stageId));
            return rain;
        }

        /// <summary>Integrator hook: true road height under the player so
        /// splashes sit on the deck (bridges/Ring Road). Without it the
        /// camera-relative fallback below is used.</summary>
        public void SetGroundHeight(float y) { groundY = y; hasGroundY = true; }

        public void SetWeather(NeonWeather value)
        {
            weather = value;
            // G95 sheen: wet stages are soaked (concept mirror road),
            // damp keeps a real sheen. Road/paint owners read the
            // _AfareetWetnessBoost global / WetnessChanged.
            float wet = value == NeonWeather.Rain ? 1f
                : value == NeonWeather.Wet ? 0.92f
                : value == NeonWeather.Damp ? 0.45f : 0f;
            if (!Mathf.Approximately(wet, WetnessBoost))
            {
                WetnessBoost = wet;
                Shader.SetGlobalFloat("_AfareetWetnessBoost", wet);
                WetnessChanged?.Invoke(wet);
            }
            var budget = NeonDensityPolicy.CurrentBudget();
            if (value == NeonWeather.Rain && budget.RainParticles > 0)
            {
                EnsureStreaks(budget);
                streaks.Play();
            }
            else if (streaks != null) streaks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (splashFilter != null)
                splashFilter.gameObject.SetActive(
                    value == NeonWeather.Rain && budget.SplashRings > 0);
            // Ground spray mist on wet/rain stages (not Low: budget
            // RainParticles is 0 there, mist follows the same gate).
            bool mistOn = (value == NeonWeather.Rain ||
                           value == NeonWeather.Wet) &&
                          budget.RainParticles > 0;
            if (mistOn) EnsureMist(budget);
            if (mist != null)
            {
                if (mistOn && !mist.isPlaying) mist.Play();
                if (!mistOn && mist.isPlaying)
                    mist.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// <summary>Boost a material's smoothness for wet sheen when the
        /// shader exposes it; safe no-op otherwise.</summary>
        public static void ApplyWetSheen(Material material, float wetness01)
        {
            if (material == null) return;
            float wet = Mathf.Clamp01(wetness01);
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness",
                    Mathf.Lerp(.45f, .97f, wet));
            if (material.HasProperty("_Wetness"))
                material.SetFloat("_Wetness", wet);
        }

        private void OnEnable() =>
            MobileRenderQualityController.TierChanged += OnTierChanged;
        private void OnDisable() =>
            MobileRenderQualityController.TierChanged -= OnTierChanged;
        private void OnTierChanged(QualityTierBudget _) => SetWeather(weather);

        private void EnsureStreaks(NeonDensityBudget budget)
        {
            if (streaks == null)
            {
                var go = new GameObject("Rain Streaks");
                go.transform.SetParent(transform, false);
                streaks = go.AddComponent<ParticleSystem>();
                var main = streaks.main;
                main.loop = true;
                main.startLifetime = .55f;
                main.startSpeed = 0f;
                main.startSize = .55f;
                main.startColor = new Color(.72f, .84f, 1f, .62f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = 0f;
                var emission = streaks.emission;
                emission.rateOverTime = budget.RainParticles / .55f;
                var shape = streaks.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(46f, 1f, 46f);
                var velocity = streaks.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = new ParticleSystem.MinMaxCurve(-2.2f);
                velocity.y = new ParticleSystem.MinMaxCurve(-21f);
                velocity.z = new ParticleSystem.MinMaxCurve(0f);
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 2.6f;
                renderer.velocityScale = .045f;
                renderer.sharedMaterial = NeonDensityMaterials.RainStreak();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (renderer.sharedMaterial.HasProperty("_MainTex") &&
                    renderer.sharedMaterial.GetTexture("_MainTex") == null)
                    renderer.sharedMaterial.SetTexture("_MainTex", StreakTexture());
                main.maxParticles = budget.RainParticles;
            }
            else
            {
                var main = streaks.main;
                main.maxParticles = budget.RainParticles;
                var emission = streaks.emission;
                emission.rateOverTime = budget.RainParticles / .55f;
            }
            EnsureSplash(budget);
        }

        /// <summary>Elongated soft streak: bright core, feathered ends.</summary>
        private static Texture2D streakTexture;
        private static Texture2D StreakTexture()
        {
            if (streakTexture != null) return streakTexture;
            const int w = 16, h = 64;
            streakTexture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            { name = "NeonDensityRainStreak", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + .5f) / w * 2f - 1f;
                float v = (y + .5f) / h;
                float core = Mathf.Exp(-u * u * 9f);
                float ends = Mathf.Sin(v * Mathf.PI);
                pixels[y * w + x] = new Color(1f, 1f, 1f, core * ends * ends);
            }
            streakTexture.SetPixels(pixels);
            streakTexture.Apply(false, true);
            return streakTexture;
        }

        private void EnsureSplash(NeonDensityBudget budget)
        {
            if (splashFilter != null) return;
            var go = new GameObject("Rain Splash Rings");
            go.transform.SetParent(transform, false);
            splashMesh = new Mesh { name = "NeonDensitySplashRings" };
            splashMesh.MarkDynamic();
            splashFilter = go.AddComponent<MeshFilter>();
            splashFilter.sharedMesh = splashMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = NeonDensityMaterials.SplashRing();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Low, wide, soft spray haze hugging the road —
        /// the concept's tyre-spray atmosphere. Emission scales with
        /// camera speed in LateUpdate; alpha stays subtle.</summary>
        private void EnsureMist(NeonDensityBudget budget)
        {
            if (mist != null) return;
            var go = new GameObject("Ground Spray Mist");
            go.transform.SetParent(transform, false);
            mist = go.AddComponent<ParticleSystem>();
            var main = mist.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startColor = new Color(0.55f, 0.72f, 0.95f, 0.10f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.Clamp(budget.RainParticles / 4, 40, 220);
            var emission = mist.emission;
            emission.rateOverTime = 0f;
            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(34f, 0.6f, 34f);
            var velocity = mist.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = new ParticleSystem.MinMaxCurve(0.35f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = NeonDensityMaterials.RainStreak();
            // Soft gradient texture, never white squares (Wet stages
            // never create the streak system that sets it).
            if (renderer.sharedMaterial.HasProperty("_MainTex") &&
                renderer.sharedMaterial.GetTexture("_MainTex") == null)
                renderer.sharedMaterial.SetTexture("_MainTex", StreakTexture());
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var camPos = cam.transform.position;
            if (streaks != null && IsRaining)
                streaks.transform.position = camPos + Vector3.up * 13f +
                    cam.transform.forward * 8f;
            if (mist != null && mist.isPlaying)
            {
                float speed = hasLastCamPos && Time.deltaTime > 0f
                    ? Vector3.Distance(camPos, lastCamPos) / Time.deltaTime
                    : 0f;
                // Subtle at town speed, present at racing speed.
                float t = Mathf.Clamp01((speed - 8f) / 34f);
                var emission = mist.emission;
                emission.rateOverTime = 6f + t * 42f;
                float y = (hasGroundY ? groundY : camPos.y - 2.2f) + 0.45f;
                mist.transform.position = new Vector3(
                    camPos.x + cam.transform.forward.x * 10f, y,
                    camPos.z + cam.transform.forward.z * 10f);
            }
            lastCamPos = camPos;
            hasLastCamPos = true;
            UpdateSplash(camPos);
        }

        private void UpdateSplash(Vector3 camPos)
        {
            if (splashFilter == null || !splashFilter.gameObject.activeSelf) return;
            var budget = NeonDensityPolicy.CurrentBudget();
            float y = (hasGroundY ? groundY : camPos.y - 2.2f) + .03f;
            if (Time.time >= nextSplash && ringCentres.Count < budget.SplashRings)
            {
                nextSplash = Time.time + .035f;
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float radius = 2f + (float)rng.NextDouble() * 17f;
                ringCentres.Add(new Vector3(
                    camPos.x + Mathf.Cos(angle) * radius, y,
                    camPos.z + Mathf.Sin(angle) * radius));
                ringAges.Add(0f);
            }
            const int sides = 12;
            var verts = new List<Vector3>(ringCentres.Count * sides * 2);
            var colors = new List<Color>(ringCentres.Count * sides * 2);
            var tris = new List<int>(ringCentres.Count * sides * 6);
            for (int i = ringCentres.Count - 1; i >= 0; i--)
            {
                ringAges[i] += Time.deltaTime;
                float t = ringAges[i] / .55f;
                if (t >= 1f)
                {
                    ringCentres.RemoveAt(i); ringAges.RemoveAt(i); continue;
                }
                float r = .08f + t * .42f;
                float alpha = (1f - t) * .6f;
                int start = verts.Count;
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(ringCentres[i] + dir * (r * .78f));
                    verts.Add(ringCentres[i] + dir * r);
                    colors.Add(new Color(.75f, .88f, 1f, alpha));
                    colors.Add(new Color(.75f, .88f, 1f, alpha * .25f));
                }
                for (int s = 0; s < sides; s++)
                {
                    int a0 = start + s * 2, a1 = start + ((s + 1) % sides) * 2;
                    tris.Add(a0); tris.Add(a1); tris.Add(a0 + 1);
                    tris.Add(a1); tris.Add(a1 + 1); tris.Add(a0 + 1);
                }
            }
            splashMesh.Clear();
            if (verts.Count == 0) return;
            splashMesh.SetVertices(verts);
            splashMesh.SetColors(colors);
            splashMesh.SetTriangles(tris, 0);
            splashMesh.bounds = new Bounds(camPos, Vector3.one * 90f);
        }

        private void OnDestroy()
        {
            if (WetnessBoost > 0f)
            {
                WetnessBoost = 0f;
                Shader.SetGlobalFloat("_AfareetWetnessBoost", 0f);
            }
        }
    }
}
