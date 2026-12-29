using UnityEngine;
using Afareet.World;

namespace Afareet.Vehicle
{
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class HeroCarVfx : MonoBehaviour
    {
        private static readonly Color NitroPurple = new Color(.52f, .02f, 1f);
        private static readonly Color NitroCyan = new Color(.05f, .8f, 1f);

        private ArcadeCarController car;
        private Light nitroGlow;
        private TrailRenderer leftDriftGlow;
        private TrailRenderer rightDriftGlow;
        // Q4: hero presentation obeys the same tier/reduced-motion budget
        // as pooled VFX (read once in Awake, never per frame).
        private float glowScale = 1f;
        private float lastWidth = -1f;
        private float lastLife = -1f;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            var budget = VehiclePooledVfx.CurrentBudget(out var reducedMotion);
            // Low tier (no heat/streak budget) or reduced motion: dimmer
            // point light, coarser trail vertices — presentation, not cost.
            glowScale = reducedMotion ? 0.55f
                : budget.SpeedStreakParticles == 0 ? 0.75f : 1f;
            leftDriftGlow = CreateGlowTrail("Left Drift Glow", new Vector3(-.92f, .2f, -1.32f));
            rightDriftGlow = CreateGlowTrail("Right Drift Glow", new Vector3(.92f, .2f, -1.32f));

            nitroGlow = new GameObject("Nitro Spirit Glow").AddComponent<Light>();
            nitroGlow.transform.SetParent(transform, false);
            nitroGlow.transform.localPosition = new Vector3(0f, .42f, -1.85f);
            nitroGlow.type = LightType.Point;
            nitroGlow.shadows = LightShadows.None;
            nitroGlow.color = NitroPurple;
            nitroGlow.range = 7f;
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
            var width = Mathf.Lerp(.13f, .23f, driftPower) * glowScale;
            var life = Mathf.Lerp(.24f, .42f, driftPower);
            // Epsilon-gated: TrailRenderer property sets dirty its mesh.
            if (Mathf.Abs(width - lastWidth) > .002f)
            {
                lastWidth = width;
                leftDriftGlow.startWidth = width;
                rightDriftGlow.startWidth = width;
            }
            if (Mathf.Abs(life - lastLife) > .005f)
            {
                lastLife = life;
                leftDriftGlow.time = life;
                rightDriftGlow.time = life;
            }

            var nitro = car.NitroActive && car.NitroEnergy > 0f;
            var targetIntensity = nitro ? Mathf.Lerp(7.5f, 10f, speedBlend) * glowScale : 0f;
            nitroGlow.intensity = Mathf.MoveTowards(nitroGlow.intensity, targetIntensity, Time.deltaTime * 18f);
            nitroGlow.range = Mathf.Lerp(6.5f, nitro ? 9f : 7f, speedBlend);
            nitroGlow.color = Color.Lerp(NitroPurple, NitroCyan, 1f - car.NitroEnergy);
        }

        private void OnDisable()
        {
            // No frozen glow/trails if the hero is disabled mid-nitro/drift.
            if (leftDriftGlow != null) leftDriftGlow.emitting = false;
            if (rightDriftGlow != null) rightDriftGlow.emitting = false;
            if (nitroGlow != null) nitroGlow.intensity = 0f;
            lastWidth = -1f;
            lastLife = -1f;
        }

        private TrailRenderer CreateGlowTrail(string name, Vector3 localPosition)
        {
            var trail = new GameObject(name).AddComponent<TrailRenderer>();
            trail.transform.SetParent(transform, false);
            trail.transform.localPosition = localPosition;
            trail.time = .34f;
            trail.startWidth = .19f;
            trail.endWidth = 0f;
            trail.minVertexDistance = glowScale < 1f ? .14f : .08f;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(.28f, .92f),
                new Keyframe(.68f, .48f),
                new Keyframe(1f, 0f));
            trail.startColor = new Color(1f, .55f, .05f, 1f);
            trail.endColor = new Color(.52f, .02f, 1f, 0f);
            trail.material = RuntimeMaterials.Trail(new Color(.72f, .08f, 1f));
            trail.emitting = false;
            return trail;
        }
    }
}
