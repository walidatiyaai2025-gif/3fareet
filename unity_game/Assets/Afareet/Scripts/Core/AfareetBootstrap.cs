using System;
using System.Collections;
using Afareet.CareerRuntime;
using Afareet.Progression;
using Afareet.Race;
using Afareet.Traffic;
using Afareet.UI;
using Afareet.Vehicle;
using Afareet.World;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>
    /// Runtime bootstrap + stage flow. Menu first: profile/career/stage
    /// state load, the stage-select screen shows, and only the chosen
    /// stage's track is built (behind the loading transition). Choosing a
    /// different stage from pause/results tears the current race down in
    /// place and builds the new stage — no scene reload, so the
    /// self-installed passes (traffic, HUD, music) keep living and simply
    /// rebind to the new route/player; traffic is explicitly notified.
    /// </summary>
    public sealed class AfareetBootstrap : MonoBehaviour
    {
        private const string RootName = "AFAREET_RUNTIME";

        private RaceDirector race;
        private PrototypeHud hud;
        private ArcadeCarConfig vehicleConfig;
        private ChaseCameraConfig cameraConfig;
        private StageDefinition currentStage;
        private string lastCountdownText = string.Empty;
        private bool resultsSettled;
        private bool loadingStage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreatePrototype()
        {
            if (GameObject.Find(RootName) != null) return;

            Application.targetFrameRate = 60;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.AutoRotation;
            QualitySettings.vSyncCount = 0;

            var root = new GameObject(RootName);
            DontDestroyOnLoad(root);
            root.AddComponent<AfareetBootstrap>().Build();
        }

        private void Build()
        {
            vehicleConfig = LoadConfig<ArcadeCarConfig>("Config/ArcadeCarConfig");
            cameraConfig = LoadConfig<ChaseCameraConfig>("Config/ChaseCameraConfig");
            SetupLighting();
            // Profile/career/stage wiring: load wallet/garage/career and
            // per-stage progress before the select screen reads them.
            PlayerProfileStore.EnsureLoaded();
            StageCareerStore.EnsureLoaded();
            Debug.Log(
                $"AFAREET_PROFILE_ACTIVE equipped={PlayerProfileStore.EquippedVehicleId} " +
                $"coins={PlayerProfileStore.Profile.Coins} " +
                $"spirit={PlayerProfileStore.Profile.Spirit} " +
                $"stars={PlayerProfileStore.Career.Stars} " +
                $"node={PlayerProfileStore.CurrentDefinition.Node.Id} " +
                $"stage={StageCareerStore.SelectedStage.Id} " +
                $"stageStars={StageCareerStore.TotalStarsForUnlock} verified=false");

            CreateMenuCamera();
            gameObject.AddComponent<UnitySplashOverlay>();
            StageSelectOverlay.StageChosen += OnStageChosen;
            StageSelectOverlay.Show(canClose: false);
        }

        private void OnStageChosen(string stageId)
        {
            var definition = StageRegistry.FindOrDefault(stageId);
            if (loadingStage)
                return;
            if (race != null && currentStage != null &&
                currentStage.Id == definition.Id)
            {
                // Re-picked the stage already built (from pause/results):
                // back to the race as-is, no rebuild.
                StageSelectOverlay.HideLoading();
                return;
            }
            StartCoroutine(LoadStage(definition));
        }

        private IEnumerator LoadStage(StageDefinition definition)
        {
            loadingStage = true;
            StageSelectOverlay.ShowLoading(definition);
            // Let the loading card actually render before the synchronous
            // track build blocks the main thread.
            yield return null;
            yield return null;

            TeardownRace();
            CairoTrafficPass.NotifyStageChanged();
            // Destroy() is deferred to end of frame; wait so the old
            // stage's "Waypoint NN" objects cannot be mistaken for the
            // new stage's route by name-scanning passes.
            yield return null;

            try
            {
                BuildRace(definition);
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    $"AFAREET_STAGE_BUILD_FAILED stage={definition.Id} " +
                    $"reason={exception.GetType().Name} verified=false");
                // Never strand the player on a loading screen: fall back
                // to stage 1, which is always buildable.
                if (definition.Id != StageRegistry.Default.Id)
                {
                    TeardownRace();
                    CairoTrafficPass.NotifyStageChanged();
                    yield return null;
                    BuildRace(StageRegistry.Default);
                }
            }

            StageSelectOverlay.HideLoading();
            loadingStage = false;
        }

        private void BuildRace(StageDefinition definition)
        {
            currentStage = definition;
            resultsSettled = false;
            lastCountdownText = string.Empty;
            CairoTrafficPass.DensityScale = definition.TrafficDensity;

            var track = BuildTrack(definition);
            var player = CarFactory.CreatePlayer(
                track.StartPosition, track.StartRotation, transform, vehicleConfig,
                PlayerProfileStore.EquippedVehicleId);

            race = gameObject.AddComponent<RaceDirector>();
            race.Configure(player, track);

            for (var i = 0; i < 3; i++)
            {
                var ai = CarFactory.CreateRival(
                    i, track.GridPosition(i + 1), track.StartRotation, transform,
                    vehicleConfig);
                ai.gameObject.AddComponent<AiRacer>()
                    .Configure(track.Waypoints, i, definition.RivalPaceScale);
                race.RegisterRival(ai);
            }

            CreateCamera(player.transform, cameraConfig);
            hud = gameObject.AddComponent<PrototypeHud>();
            hud.Configure(player, race);

            race.PauseChanged += OnRacePauseChanged;
            race.ResultsReady += OnRaceResultsReady;

            Debug.Log(
                $"AFAREET_STAGE_ACTIVE stage={definition.Id} " +
                $"difficulty={definition.Difficulty} " +
                $"rivalPaceScale={definition.RivalPaceScale:F2} " +
                $"trafficDensity={definition.TrafficDensity:F2} " +
                $"waypoints={track.Waypoints.Count} verified=false");
        }

        private TrackRuntime BuildTrack(StageDefinition definition)
        {
            if (StageBuilderResolver.TryBuildTrack(
                    definition, transform, out var built, out var failure))
            {
                // Some builders return a result wrapper exposing .Track
                // (Ring Road); unwrap it instead of falling back.
                if (built is not TrackRuntime && built != null)
                    built = built.GetType().GetProperty("Track")?.GetValue(built);
                if (built is TrackRuntime track && track.Waypoints.Count >= 2)
                    return track;
            }

            // Stage builder not integrated yet (or broken): keep the game
            // playable on the Cairo night track and say so in the log
            // instead of crashing the menu flow.
            Debug.LogWarning(
                $"AFAREET_STAGE_BUILDER_FALLBACK stage={definition.Id} " +
                $"reason={failure ?? "invalid-track"} fallback=cairo_night verified=false");
            return CairoTrackBuilder.Build(transform);
        }

        private void TeardownRace()
        {
            if (race != null)
            {
                race.PauseChanged -= OnRacePauseChanged;
                race.ResultsReady -= OnRaceResultsReady;
                Destroy(race);
                race = null;
            }
            if (hud != null)
            {
                Destroy(hud);
                hud = null;
            }
            // Track root, player, rivals and camera are all children of
            // the bootstrap root (stage builders receive it as parent).
            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            currentStage = null;
        }

        private void Update()
        {
            if (race == null)
                return;

            if (race.Phase != RaceRoundPhase.Results)
                resultsSettled = false;

            // Countdown one-shots on each displayed step change (3/2/1/GO).
            var countdownText = race.CountdownText;
            if (countdownText == lastCountdownText)
                return;
            lastCountdownText = countdownText;
            if (!string.IsNullOrEmpty(countdownText))
                CairoMusicLifecycle.PlayCountdown(countdownText == "GO!");
        }

        private void OnRacePauseChanged(bool paused)
        {
            // One pause truth for music + engine + SFX (UAUD-003).
            CairoMusicLifecycle.SetGamePaused(paused);
        }

        private void OnRaceResultsReady(float finishTime)
        {
            var position = race.Position;
            CairoMusicLifecycle.PlayFinish(position <= 1);
            if (resultsSettled)
                return;
            resultsSettled = true;

            try
            {
                var nodeId = PlayerProfileStore.CurrentDefinition.Node.Id;
                var multiplier = race.HasPlayerFinishRewardSnapshot
                    ? race.PlayerFinishRewardSnapshot.RewardMultiplier
                    : 1d;
                var summary = PlayerProfileStore.SettleRaceResults(
                    position,
                    multiplier,
                    $"race:{nodeId}:{DateTime.UtcNow.Ticks}");
                var stageSummary = StageCareerStore.RecordStageResult(
                    currentStage?.Id, position);
                Debug.Log(
                    $"AFAREET_RACE_SETTLED node={summary.NodeId} " +
                    $"stage={stageSummary.StageId} " +
                    $"position={summary.Position} stars={summary.StarsEarned} " +
                    $"stageBestStars={stageSummary.BestStars} " +
                    $"stageNewBestStars={stageSummary.NewBestStars} " +
                    $"totalStars={summary.TotalStars} coins=+{summary.CoinsGranted} " +
                    $"spirit=+{summary.SpiritGranted} " +
                    $"unlock={summary.VehicleUnlockedId ?? "none"} " +
                    $"equipped={summary.EquippedVehicleId} " +
                    $"wallet={summary.WalletCoins}/{summary.WalletSpirit} verified=false");
            }
            catch (Exception exception)
            {
                // Settlement must never break the results screen; the claim
                // ledger keeps a later retry idempotent.
                Debug.LogWarning(
                    $"AFAREET_RACE_SETTLE_FAILED reason={exception.GetType().Name} " +
                    "results=shown verified=false");
            }
        }

        private void OnDestroy()
        {
            StageSelectOverlay.StageChosen -= OnStageChosen;
            if (race == null)
                return;
            race.PauseChanged -= OnRacePauseChanged;
            race.ResultsReady -= OnRaceResultsReady;
        }

        private static void SetupLighting()
        {
            // Mirrors CairoNightLightingPolicy.Hierarchy so the first frames
            // (before the lighting pass refresh) are already readable; the
            // pass re-applies the same hierarchy as trilight ambient.
            RenderSettings.ambientLight = new Color(0.28f, 0.30f, 0.46f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.10f, 0.13f, 0.27f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0028f;

            var moon = new GameObject("Moon Light").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.68f, 1f);
            moon.intensity = 1.6f;
            moon.transform.rotation = Quaternion.Euler(42f, -28f, 0f);
            moon.shadows = LightShadows.Soft;
        }

        private void CreateMenuCamera()
        {
            // Backdrop camera for the select screen (no track/player yet);
            // torn down with the other bootstrap children on stage load.
            var cameraObject = new GameObject("Menu Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.04f, 0.05f, 0.14f);
            cameraObject.AddComponent<AudioListener>();
        }

        private void CreateCamera(Transform target, ChaseCameraConfig config)
        {
            var cameraObject = new GameObject("Racing Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 65f;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 850f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.06f, 0.09f, 0.22f);
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<ChaseCamera>().Configure(target, config);
        }

        private static T LoadConfig<T>(string resourcePath) where T : ScriptableObject
        {
            var config = Resources.Load<T>(resourcePath);
            if (config == null)
                throw new MissingReferenceException($"Required config is missing at Resources/{resourcePath}.");
            return config;
        }
    }
}
