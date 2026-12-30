using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Subtle vertex accent lights for the hero. 95% wave: the emissive
    /// shoulder cubes and gold spine cube are DELETED (they read as
    /// glowing slabs stuck on the body), and light intensities are cut
    /// ~65% with concept colours — warm-white front wash, red-violet
    /// rear wash tying into the light bar, dim violet rim wash both
    /// sides. No cyan/pink floodlights. All ForceVertex, so the
    /// per-pixel budget (hero underglow + nitro) stays honest.
    /// </summary>
    public sealed class HeroSignatureLightPass : MonoBehaviour
    {
        private ArcadeCarController car;
        private float nextScan;
        private Light frontLight;
        private Light rearLight;
        private Light leftRimGlow;
        private Light rightRimGlow;
        private float nitroBlend;

        private static readonly Color FrontWash = new Color(0.85f, 0.90f, 1f);
        private static readonly Color RearWash = new Color(0.85f, 0.10f, 0.35f);
        private static readonly Color RimWash = new Color(0.42f, 0.08f, 0.92f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeroSignatureLightPass>() != null) return;
            var host = new GameObject("AFAREET HERO SIGNATURE LIGHT PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<HeroSignatureLightPass>();
        }

        private void Update()
        {
            if (car == null)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero == null) return;
                car = hero.GetComponent<ArcadeCarController>();
                if (car == null) return;

                frontLight = AddLight(hero.transform, "Front Signature Wash",
                    new Vector3(0f, .70f, 2.05f), FrontWash, 2.6f, 0.9f);
                rearLight = AddLight(hero.transform, "Rear Signature Wash",
                    new Vector3(0f, .65f, -2.05f), RearWash, 3.0f, 1.1f);
                leftRimGlow = AddLight(hero.transform, "Left Rim Wash",
                    new Vector3(-1.05f, .40f, -.05f), RimWash, 2.0f, 0.45f);
                rightRimGlow = AddLight(hero.transform, "Right Rim Wash",
                    new Vector3(1.05f, .40f, -.05f), RimWash, 2.0f, 0.45f);
            }

            if (frontLight == null || rearLight == null ||
                leftRimGlow == null || rightRimGlow == null)
            {
                car = null;
                return;
            }
            nitroBlend = Mathf.MoveTowards(nitroBlend,
                car.NitroActive ? 1f : 0f, Time.deltaTime * 4f);
            frontLight.intensity = Mathf.Lerp(0.9f, 1.3f, nitroBlend);
            rearLight.intensity = Mathf.Lerp(1.1f, 1.7f, nitroBlend);

            var speedBlend = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f);
            var rimIntensity = Mathf.Lerp(0.45f, 0.8f, speedBlend)
                + nitroBlend * 0.3f;
            leftRimGlow.intensity = rimIntensity;
            rightRimGlow.intensity = rimIntensity;
        }

        private static Light AddLight(Transform parent, string name,
            Vector3 localPosition, Color color, float range, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = localPosition;
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.renderMode = LightRenderMode.ForceVertex;
            return light;
        }
    }
}
