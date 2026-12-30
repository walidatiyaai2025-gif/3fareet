using UnityEngine;
using Afareet.Vehicle.Presentation;
using Afareet.World;

namespace Afareet.Vehicle
{
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class HeroCarVfx : MonoBehaviour
    {
        private ArcadeCarController car;
        private Light nitroGlow;
        private TrailRenderer leftDriftGlow;
        private TrailRenderer rightDriftGlow;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            leftDriftGlow = CreateGlowTrail("Left Drift Glow", new Vector3(-.92f, .2f, -1.32f));
            rightDriftGlow = CreateGlowTrail("Right Drift Glow", new Vector3(.92f, .2f, -1.32f));

            nitroGlow = new GameObject("Nitro Spirit Glow").AddComponent<Light>();
            nitroGlow.transform.SetParent(transform, false);
            nitroGlow.transform.localPosition = new Vector3(0f, .38f, -2.05f);
            nitroGlow.type = LightType.Point;
            nitroGlow.color = new Color(.42f, .08f, .92f);
            nitroGlow.range = CarPresentationPolicy.NitroGlowRange;
            nitroGlow.intensity = 0f;
        }

        private void Update()
        {
            if (car == null) return;
            var drifting = car.IsDrifting;
            leftDriftGlow.emitting = drifting;
            rightDriftGlow.emitting = drifting;

            var speedBlend = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f);
            var driftPower = drifting ? speedBlend : 0f;
            var width = Mathf.Lerp(.06f, .11f, driftPower);
            var life = Mathf.Lerp(.18f, .30f, driftPower);
            leftDriftGlow.startWidth = width;
            rightDriftGlow.startWidth = width;
            leftDriftGlow.time = life;
            rightDriftGlow.time = life;

            var nitro = car.NitroActive && car.NitroEnergy > 0f;
            // Policy-capped wash (was intensity 10 / range 9 floodlight).
            var targetIntensity = nitro
                ? Mathf.Lerp(1.4f, CarPresentationPolicy.NitroGlowMaxIntensity, speedBlend)
                : 0f;
            nitroGlow.intensity = Mathf.MoveTowards(nitroGlow.intensity, targetIntensity, Time.deltaTime * 10f);
            nitroGlow.range = CarPresentationPolicy.NitroGlowRange;
            nitroGlow.color = Color.Lerp(new Color(.42f, .08f, .92f), new Color(.20f, .35f, 1f), 1f - car.NitroEnergy);
        }

        private TrailRenderer CreateGlowTrail(string name, Vector3 localPosition)
        {
            var trail = new GameObject(name).AddComponent<TrailRenderer>();
            trail.transform.SetParent(transform, false);
            trail.transform.localPosition = localPosition;
            trail.time = .34f;
            trail.startWidth = .09f;
            trail.endWidth = 0f;
            trail.minVertexDistance = .08f;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(.28f, .92f),
                new Keyframe(.68f, .48f),
                new Keyframe(1f, 0f));
            trail.startColor = new Color(.55f, .15f, 1f, .8f);
            trail.endColor = new Color(.42f, .08f, .92f, 0f);
            trail.material = RuntimeMaterials.Trail(new Color(.50f, .12f, .95f));
            trail.emitting = false;
            return trail;
        }
    }
}
