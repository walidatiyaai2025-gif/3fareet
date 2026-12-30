using Afareet.Race;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Polish
{
    /// <summary>
    /// Finish beat, layered beside ProductionRaceFlowOverlay's results
    /// panel (which it never edits): on entering Results it plays a brief
    /// slow-mo (eased back to 1x, skipped under reduced motion), a confetti
    /// burst sized by finishing position, and a results-entrance banner
    /// (position + finish time) that slides/fades in above the panel.
    /// Time-scale safety: RaceDirector owns pause timeScale; this pass only
    /// writes timeScale during its 0.9s window while phase == Results and
    /// not paused, and force-restores 1x on any phase change, pause, or
    /// destroy — a restart mid-beat can never leave the game slowed.
    /// </summary>
    public sealed class RaceFinishPolish : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private static bool ReducedMotion =>
            PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        private RaceDirector race;
        private RectTransform root;
        private Rect lastSafe;
        private int lastWidth, lastHeight;
        private float nextResolveScan;

        private RectTransform banner;
        private Text bannerTitle;
        private Text bannerSub;
        private ParticleSystem confetti;
        private RaceRoundPhase lastPhase = RaceRoundPhase.Ready;
        private float finishStartedAt = -10f;
        private bool slowMoActive;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<RaceFinishPolish>() != null) return;
            var host = new GameObject("AFAREET RACE FINISH POLISH");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<RaceFinishPolish>();
        }

        private void OnDestroy() => RestoreTimeScale();

        private void Update()
        {
            if (race == null)
            {
                if (Time.unscaledTime < nextResolveScan) return;
                nextResolveScan = Time.unscaledTime + 0.25f;
                race = FindFirstObjectByType<RaceDirector>();
                if (race == null) return;
            }
            if (root == null) Build();
            PolishUiKit.ApplySafeArea(root, ref lastSafe, ref lastWidth,
                ref lastHeight);

            var phase = race.Phase;
            if (phase == RaceRoundPhase.Results &&
                lastPhase != RaceRoundPhase.Results)
                BeginFinish();
            if (phase != RaceRoundPhase.Results && slowMoActive)
                RestoreTimeScale();
            lastPhase = phase;

            if (phase != RaceRoundPhase.Results)
            {
                if (banner.gameObject.activeSelf)
                    banner.gameObject.SetActive(false);
                return;
            }

            var elapsed = Time.unscaledTime - finishStartedAt;
            if (slowMoActive)
            {
                if (race.IsPaused || elapsed >= PolishHudPolicy.FinishSlowMoSeconds)
                    RestoreTimeScale();
                else
                    Time.timeScale = PolishHudPolicy.FinishTimeScale(
                        elapsed, ReducedMotion);
            }

            // Entrance: banner drops in from above the results panel.
            var entrance = PolishHudPolicy.ResultsEntrance01(
                elapsed, ReducedMotion);
            banner.anchoredPosition = new Vector2(640f,
                Mathf.Lerp(760f, 648f, entrance));
            var titleColor = bannerTitle.color;
            titleColor.a = entrance;
            bannerTitle.color = titleColor;
            var subColor = bannerSub.color;
            subColor.a = entrance;
            bannerSub.color = subColor;
        }

        private void BeginFinish()
        {
            finishStartedAt = Time.unscaledTime;
            var position = race.HasResultsSummary
                ? race.ResultsPosition
                : RaceHudLayoutPolicy.ClampPosition(race.Position,
                    Mathf.Max(1, race.FieldSize));
            var fieldSize = race.HasResultsSummary
                ? race.ResultsFieldSize
                : Mathf.Max(1, race.FieldSize);

            bannerTitle.text = RuntimeLocalization.IsRtl
                ? RuntimeLocalization.Text("position") + " " + position +
                  "/" + fieldSize
                : PolishHudPolicy.Ordinal(position) + "  /  " + fieldSize;
            bannerTitle.color = position == 1
                ? new Color(1f, 0.85f, 0.25f)
                : Color.white;
            bannerSub.text = RuntimeLocalization.Text("time") + "  " +
                RaceHudLayoutPolicy.FormatRaceTime(race.FinishTime);
            banner.gameObject.SetActive(true);

            var count = PolishHudPolicy.ConfettiCount(position, fieldSize);
            if (count > 0 && confetti != null)
            {
                PositionConfetti();
                confetti.Emit(count);
            }
            if (position <= 3)
                SoundBank.Play(SoundBank.Id.CrowdCheer, 0.7f);
            slowMoActive = !ReducedMotion && !race.IsPaused;
        }

        private void RestoreTimeScale()
        {
            if (!slowMoActive) return;
            slowMoActive = false;
            // Only un-slow; never fight the pause owner.
            if (race == null || !race.IsPaused)
                Time.timeScale = 1f;
        }

        private void PositionConfetti()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var ahead = camera.transform.position +
                        camera.transform.forward * 9f + Vector3.up * 3.5f;
            confetti.transform.position = ahead;
            confetti.transform.rotation = Quaternion.LookRotation(
                Vector3.up, camera.transform.forward);
        }

        private void Build()
        {
            root = PolishUiKit.CreateCanvas(transform,
                "Finish Polish Canvas", 85);

            var backing = PolishUiKit.Image(root, "Finish Banner",
                new Color(0.018f, 0.012f, 0.045f, 0.88f));
            PolishUiKit.Place(backing.rectTransform,
                new Vector2(640f, 648f), new Vector2(460f, 96f));
            banner = backing.rectTransform;
            bannerTitle = PolishUiKit.Label(banner, "Finish Position", 44,
                Color.white);
            PolishUiKit.PlaceInParent(bannerTitle.rectTransform,
                new Vector2(0f, 20f), new Vector2(430f, 54f));
            bannerSub = PolishUiKit.Label(banner, "Finish Time", 22,
                new Color(0.85f, 0.90f, 1f));
            PolishUiKit.PlaceInParent(bannerSub.rectTransform,
                new Vector2(0f, -28f), new Vector2(430f, 32f));
            banner.gameObject.SetActive(false);

            BuildConfetti();
        }

        private void BuildConfetti()
        {
            var host = new GameObject("Finish Confetti");
            host.transform.SetParent(transform, false);
            confetti = host.AddComponent<ParticleSystem>();
            var main = confetti.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
            main.startRotation = new ParticleSystem.MinMaxCurve(
                0f, Mathf.PI * 2f);
            main.gravityModifier = 0.55f; // confetti flutters down
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;
            // Original palette: spirit purple / cyan / gold / white.
            var colors = new ParticleSystem.MinMaxGradient(
                new Color(0.62f, 0.20f, 1f), new Color(1f, 0.80f, 0.20f));
            colors.mode = ParticleSystemGradientMode.TwoColors;
            main.startColor = colors;
            var emission = confetti.emission;
            emission.rateOverTime = 0f;
            var shape = confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 1.6f;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = VfxMaterials.SoftAdditive();
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
