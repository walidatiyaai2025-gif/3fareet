using UnityEngine;
using Afareet.World;

namespace Afareet.Vehicle
{
    public sealed class HeroNitroTrailPass : MonoBehaviour
    {
        private static readonly Color NitroPurple = new Color(.52f, .02f, 1f, .95f);
        private static readonly Color NitroCyan = new Color(.05f, .8f, 1f, 1f);

        private ArcadeCarController car;
        private float nextScan;
        private TrailRenderer trail;
        private float trailScale = 1f;
        private float lastWidth = -1f;
        private float lastLife = -1f;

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
                var budget = VehiclePooledVfx.CurrentBudget(out var reducedMotion);
                trailScale = reducedMotion ? 0.55f
                    : budget.SpeedStreakParticles == 0 ? 0.75f : 1f;
                trail = CreateTrail(hero.transform, trailScale);
            }

            if (trail == null)
            {
                car = null;
                return;
            }
            var active = car.NitroActive && car.NitroEnergy > 0f;
            var speed = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f);
            trail.emitting = active;
            var width = Mathf.Lerp(.22f, .38f, speed) * trailScale;
            var life = Mathf.Lerp(.18f, .34f, speed);
            if (Mathf.Abs(width - lastWidth) > .002f)
            {
                lastWidth = width;
                trail.startWidth = width;
            }
            if (Mathf.Abs(life - lastLife) > .005f)
            {
                lastLife = life;
                trail.time = life;
            }
            trail.startColor = Color.Lerp(NitroPurple, NitroCyan, speed);
        }

        private void OnDisable()
        {
            if (trail != null) trail.emitting = false;
            lastWidth = -1f;
            lastLife = -1f;
        }

        private static TrailRenderer CreateTrail(Transform hero, float scale)
        {
            var trail = new GameObject("Nitro Spirit Trail").AddComponent<TrailRenderer>();
            trail.transform.SetParent(hero, false);
            trail.transform.localPosition = new Vector3(0f, .4f, -2.05f);
            trail.time = .24f;
            trail.startWidth = .28f;
            trail.endWidth = 0f;
            trail.minVertexDistance = scale < 1f ? .14f : .08f;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(.35f, .72f),
                new Keyframe(1f, 0f));
            trail.startColor = NitroPurple;
            trail.endColor = new Color(.02f, .82f, 1f, 0f);
            trail.material = RuntimeMaterials.Trail(new Color(.22f, .35f, 1f));
            trail.emitting = false;
            return trail;
        }
    }
}
