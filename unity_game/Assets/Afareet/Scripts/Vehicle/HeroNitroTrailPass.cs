using UnityEngine;
using Afareet.World;

namespace Afareet.Vehicle
{
    public sealed class HeroNitroTrailPass : MonoBehaviour
    {
        private ArcadeCarController car;
        private float nextScan;
        private TrailRenderer trail;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeroNitroTrailPass>() != null) return;
            var host = new GameObject("AFAREET HERO NITRO TRAIL PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<HeroNitroTrailPass>();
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
                trail = CreateTrail(hero.transform);
            }

            if (trail == null)
            {
                car = null;
                return;
            }
            var active = car.NitroActive && car.NitroEnergy > 0f;
            var speed = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f);
            trail.emitting = active;
            // Defect fix: was width .22-.38, time .18-.34, alpha ~1 and a
            // purple->cyan hue sweep stacked on gold factory trails and
            // violet/cyan exhaust particles (rainbow ribbon). Now a
            // narrow, short, faint single-hue violet wake.
            trail.startWidth = Mathf.Lerp(.09f, .15f, speed);
            trail.time = Mathf.Lerp(.12f, .20f, speed);
            trail.startColor = Color.Lerp(
                new Color(.58f, .32f, 1f, .40f),
                new Color(.50f, .26f, .95f, .34f), speed);
        }

        private static TrailRenderer CreateTrail(Transform hero)
        {
            var trail = new GameObject("Nitro Spirit Trail").AddComponent<TrailRenderer>();
            trail.transform.SetParent(hero, false);
            trail.transform.localPosition = new Vector3(0f, .4f, -2.05f);
            trail.time = .16f;
            trail.startWidth = .12f;
            trail.endWidth = 0f;
            trail.minVertexDistance = .08f;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(.35f, .72f),
                new Keyframe(1f, 0f));
            trail.startColor = new Color(.58f, .32f, 1f, .40f);
            trail.endColor = new Color(.50f, .26f, .95f, 0f);
            // White material: additive shader multiplies material x
            // vertex colour, so colour/alpha must live in one place.
            trail.material = RuntimeMaterials.Trail(Color.white);
            trail.emitting = false;
            return trail;
        }
    }
}
