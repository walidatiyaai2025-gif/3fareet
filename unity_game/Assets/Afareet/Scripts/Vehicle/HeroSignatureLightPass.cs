using UnityEngine;
using Afareet.World;

namespace Afareet.Vehicle
{
    public sealed class HeroSignatureLightPass : MonoBehaviour
    {
        private ArcadeCarController car;
        private float nextScan;
        private Light frontLight;
        private Light rearLight;
        private Light leftRimGlow;
        private Light rightRimGlow;
        private float nitroBlend;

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

                frontLight = AddLight(hero.transform, "Front Cyan Signature", new Vector3(0f, .78f, 2.18f), new Color(.02f, .82f, 1f), 3.8f, 2.7f);
                rearLight = AddLight(hero.transform, "Rear Purple Signature", new Vector3(0f, .52f, -2.12f), new Color(.52f, .02f, 1f), 4.4f, 3.2f);
                leftRimGlow = AddLight(hero.transform, "Left Rim Spirit Glow", new Vector3(-1.02f, .42f, -.05f), new Color(.52f, .02f, 1f), 2.5f, 1.15f);
                rightRimGlow = AddLight(hero.transform, "Right Rim Spirit Glow", new Vector3(1.02f, .42f, -.05f), new Color(.02f, .82f, 1f), 2.5f, 1.15f);
                AddSilhouetteParts(hero.transform);
            }

            if (frontLight == null || rearLight == null ||
                leftRimGlow == null || rightRimGlow == null)
            {
                car = null;
                return;
            }
            nitroBlend = Mathf.MoveTowards(nitroBlend, car.NitroActive ? 1f : 0f, Time.deltaTime * 4f);
            frontLight.intensity = Mathf.Lerp(2.7f, 4.1f, nitroBlend);
            rearLight.intensity = Mathf.Lerp(3.2f, 5.2f, nitroBlend);
            rearLight.color = Color.Lerp(new Color(.52f, .02f, 1f), new Color(.02f, .82f, 1f), nitroBlend);

            var speedBlend = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f);
            var rimIntensity = Mathf.Lerp(1.15f, 2.05f, speedBlend) + nitroBlend * .75f;
            leftRimGlow.intensity = rimIntensity;
            rightRimGlow.intensity = rimIntensity;
            leftRimGlow.color = Color.Lerp(new Color(.52f, .02f, 1f), new Color(.02f, .82f, 1f), nitroBlend * .7f);
            rightRimGlow.color = Color.Lerp(new Color(.02f, .82f, 1f), new Color(1f, .48f, .035f), nitroBlend * .55f);
        }

        private static void AddSilhouetteParts(Transform hero)
        {
            var purple = RuntimeMaterials.Lit(new Color(.52f, .02f, 1f), .2f, .88f, 3.6f);
            var cyan = RuntimeMaterials.Lit(new Color(.02f, .82f, 1f), .18f, .9f, 3.2f);
            var gold = RuntimeMaterials.Lit(new Color(1f, .48f, .035f), .25f, .9f, 2.5f);

            AddPart(hero, "Left Spirit Shoulder", new Vector3(-.905f, .76f, -1.58f), new Vector3(.07f, .30f, .72f), purple, Quaternion.Euler(0f, 0f, -13f));
            AddPart(hero, "Right Spirit Shoulder", new Vector3(.905f, .76f, -1.58f), new Vector3(.07f, .30f, .72f), cyan, Quaternion.Euler(0f, 0f, 13f));
            AddPart(hero, "Rear Gold Spine", new Vector3(0f, .955f, -1.62f), new Vector3(.10f, .05f, .95f), gold, Quaternion.identity);
        }

        private static void AddPart(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material, Quaternion localRotation)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = localRotation;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().material = material;
        }

        private static Light AddLight(Transform parent, string name, Vector3 localPosition, Color color, float range, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = localPosition;
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            // Signature accents are vertex lights; hero underglow + nitro
            // glow are the only vehicle lights in the per-pixel budget
            // (U3D-LGT-002 practical cap).
            light.renderMode = LightRenderMode.ForceVertex;
            return light;
        }
    }
}
