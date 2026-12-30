using System;
using System.Collections;
using System.Collections.Generic;
using Afareet.CareerRuntime;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using Afareet.Rendering.NeonNight;
using Afareet.Race;
using Afareet.Race.AI;
using Afareet.Traffic;
using Afareet.UI;
using Afareet.UI.Content;
using Afareet.UI.Menu;
using Afareet.Vehicle;
using Afareet.World;
using Afareet.World.NeonDensity;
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
        private ModeRaceController modeController;
        private PhotoModeOverlay photoMode;
        private RaceContentTracker contentTracker;
        private ArcadeCarConfig upgradedConfig;
        private string builtRaceSignature = string.Empty;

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
            // Activation order: first-run defaults, then quality
            // auto-detect applied before any screen/stage reads the tier.
            FirstRunDefaults.ApplyIfNeeded();
            MobileRenderQualityController.EnsureBootedAndApplied();
            vehicleConfig = LoadConfig<ArcadeCarConfig>("Config/ArcadeCarConfig");
            cameraConfig = LoadConfig<ChaseCameraConfig>("Config/ChaseCameraConfig");
            SetupLighting();
            // Profile/career/stage wiring: load wallet/garage/career and
            // per-stage progress before the select screen reads them.
            PlayerProfileStore.EnsureLoaded();
            StageCareerStore.EnsureLoaded();
            CareerModesStore.EnsureLoaded();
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
            StageSelectOverlay.Closed += OnStageSelectClosed;
            MainMenuOverlay.RaceRequested += OnStageChosen;
            // Menu first: modes/cups/garage/paint/daily, then stage select.
            MainMenuOverlay.Show();
        }

        private void OnStageChosen(string stageId)
        {
            var definition = StageRegistry.FindOrDefault(stageId);
            if (loadingStage)
                return;
            if (race != null && currentStage != null &&
                currentStage.Id == definition.Id &&
                builtRaceSignature == RaceSignature() &&
                race.Phase != RaceRoundPhase.Results &&
                CareerModesStore.ActiveCupId == null &&
                !CareerModesStore.DailyRaceArmed)
            {
                // Re-picked the stage already built (from pause/results)
                // with the same mode/garage/paint: back to the race as-is.
                StageSelectOverlay.HideLoading();
                return;
            }
            StartCoroutine(LoadStage(definition));
        }

        private void OnStageSelectClosed()
        {
            // Backing out of stage select before any race (or from the
            // results screen) returns to the main menu so garage/paint/
            // modes stay reachable between races.
            if (race == null || race.Phase == RaceRoundPhase.Results)
                MainMenuOverlay.Show();
        }

        private static string RaceSignature() =>
            CareerModesStore.SelectedMode.Key + "|" +
            CareerModesStore.LevelOf(UpgradeTrack.Engine) + "," +
            CareerModesStore.LevelOf(UpgradeTrack.Tires) + "," +
            CareerModesStore.LevelOf(UpgradeTrack.Nitro) + "," +
            CareerModesStore.LevelOf(UpgradeTrack.Visual) + "|" +
            CareerModesStore.SelectedPaint.Id;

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

            var buildFailed = false;
            try
            {
                BuildRace(definition);
            }
            catch (Exception exception)
            {
                // NOTE: no yield inside catch (CS1631); the fallback
                // teardown/build below runs after the catch block.
                buildFailed = true;
                Debug.LogError(
                    $"AFAREET_STAGE_BUILD_FAILED stage={definition.Id} " +
                    $"reason={exception.GetType().Name} verified=false");
            }

            // Outside the catch: yield is illegal inside a catch
            // clause (CS1631, audit A).
            if (buildFailed)
            {
                // Never strand the player on a loading screen: fall back
                // to stage 1, which is always buildable. If even the
                // fallback throws, return to the main menu instead of
                // leaving loadingStage latched (which would silently
                // swallow every later stage choice).
                TeardownRace();
                CairoTrafficPass.NotifyStageChanged();
                yield return null;
                var fallbackBuilt = false;
                if (definition.Id != StageRegistry.Default.Id)
                {
                    try
                    {
                        BuildRace(StageRegistry.Default);
                        fallbackBuilt = true;
                    }
                    catch (Exception exception)
                    {
                        Debug.LogError(
                            "AFAREET_STAGE_FALLBACK_FAILED " +
                            $"reason={exception.GetType().Name} verified=false");
                        TeardownRace();
                    }
                }
                if (!fallbackBuilt)
                    MainMenuOverlay.Show();
            }

            StageSelectOverlay.HideLoading();
            loadingStage = false;
        }

        private void BuildRace(StageDefinition definition)
        {
            currentStage = definition;
            resultsSettled = false;
            lastCountdownText = string.Empty;
            var mode = CareerModesStore.SelectedMode;
            builtRaceSignature = RaceSignature();
            // Post grade/weather + handling wet-grip resolve from this
            // stage (not just the persisted selection, which can differ
            // after a fallback build).
            AfareetPostFxPass.SetStageId(definition.Id);
            // Advanced graphics: drop the previous stage's instanced
            // props before builders register this stage's.
            AdvancedGraphicsBootstrap.Instance?.ClearStageProps();
            // Traffic: stage density x mode scale x quality tier budget
            // (Low 0.45x .. Ultra 1.0x) so weak devices shed traffic.
            var trafficScale = MobileRenderQualityController.HasAppliedTier
                ? MobileRenderQualityController.CurrentBudget.TrafficDensityScale
                : 1f;
            CairoTrafficPass.DensityScale =
                definition.TrafficDensity * mode.TrafficScale * trafficScale;

            var track = BuildTrack(definition);
            // Neon-night wave (integration): pin per-stage wet/neon/
            // bloom/fog globals, then spawn the density layer along
            // the built centreline. Density root is a child of this
            // bootstrap root, so TeardownRace destroys it with the
            // track. A density failure must never kill the race.
            NeonNightBootstrap.SetStage(definition.Id);
            try
            {
                var centreline = new List<Vector3>(track.Waypoints.Count);
                foreach (var waypoint in track.Waypoints)
                    centreline.Add(waypoint.position);
                var density = NeonDensityRegistry.BuildAlongRoute(
                    transform, definition.Id, centreline,
                    StageAiProfile.ForStageId(definition.Id)
                        .RoadHalfWidthMeters,
                    closedLoop: true, seed: 7);
                Debug.Log(
                    $"AFAREET_NEON_DENSITY stage={definition.Id} " +
                    $"chunks={density.Chunks} drawCalls={density.DrawCalls} " +
                    $"storefronts={density.Storefronts} " +
                    $"billboards={density.Billboards} props={density.Props} " +
                    $"parked={density.ParkedCars} verified=false");
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    $"AFAREET_NEON_DENSITY_FAILED stage={definition.Id} " +
                    $"reason={exception.GetType().Name} verified=false");
            }
            // Garage upgrades scale a clone of the stock config for the
            // player only; rivals keep stock tuning.
            upgradedConfig = GaragePaintApplier.CreateUpgradedConfig(vehicleConfig);
            var player = CarFactory.CreatePlayer(
                track.StartPosition, track.StartRotation, transform,
                upgradedConfig != null ? upgradedConfig : vehicleConfig,
                PlayerProfileStore.EquippedVehicleId);
            GaragePaintApplier.ApplyPaintAndVisual(player);

            race = gameObject.AddComponent<RaceDirector>();
            race.Configure(player, track, mode.Laps);

            var rivals = new List<ArcadeCarController>();
            for (var i = 0; i < mode.RivalCount; i++)
            {
                var ai = CarFactory.CreateRival(
                    i, track.GridPosition(i + 1), track.StartRotation, transform,
                    vehicleConfig);
                // Brain-driven rivals (personalities, racing line,
                // mistakes, blocking). Pace scale single source:
                // StageRegistry x mode; difficulty tier from stage.
                // Holds the grid until RaceDirector green light.
                ai.gameObject.AddComponent<AiOpponentDriver>()
                    .Configure(track.Waypoints, i, definition.Id,
                        AiDifficulty.FromStageDifficulty(definition.Difficulty),
                        definition.RivalPaceScale * mode.RivalPaceScale);
                race.RegisterRival(ai);
                rivals.Add(ai);
            }

            var routeLength = 0f;
            for (var i = 0; i < track.Waypoints.Count; i++)
                routeLength += Vector3.Distance(
                    track.Waypoints[i].position,
                    track.Waypoints[(i + 1) % track.Waypoints.Count].position);
            if (modeController == null)
                modeController = gameObject.AddComponent<ModeRaceController>();
            modeController.Configure(race, player, rivals, mode, definition, routeLength);
            if (photoMode == null)
                photoMode = gameObject.AddComponent<PhotoModeOverlay>();
            photoMode.Configure(race, player);

            CreateCamera(player.transform, cameraConfig);
            // Advanced graphics at race start: per-stage reflection
            // plane (Nile water level / road), grade, and volumetric
            // cones around the lamps the stage just spawned.
            AdvancedGraphicsBootstrap.Instance?.SetStage(definition.Id);
            hud = gameObject.AddComponent<PrototypeHud>();
            hud.Configure(player, race);
            // Content slice: tutorial + achievements + leaderboards.
            if (contentTracker == null)
                contentTracker = gameObject.AddComponent<RaceContentTracker>();
            contentTracker.Configure(
                player, race, modeController, rivals, definition.Id, mode.Key);

            race.PauseChanged += OnRacePauseChanged;
            race.ResultsReady += OnRaceResultsReady;

            Debug.Log(
                $"AFAREET_STAGE_ACTIVE stage={definition.Id} mode={mode.Key} " +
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
            CairoMusicLifecycle.SetGamePaused(false);
            // Instanced props are not scene objects; clear them with
            // the race or they would keep drawing over the menu.
            AdvancedGraphicsBootstrap.Instance?.ClearStageProps();
            if (modeController != null)
                modeController.Teardown();
            if (photoMode != null)
                photoMode.Teardown();
            if (contentTracker != null)
                contentTracker.Teardown();
            if (upgradedConfig != null)
            {
                Destroy(upgradedConfig);
                upgradedConfig = null;
            }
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
                CairoMusicLifecycle.PlayCountdownStep(
                    SoundEventPolicy.CountdownStep(countdownText));
        }

        private void OnRacePauseChanged(bool paused)
        {
            // One pause truth for music + engine + SFX (UAUD-003).
            CairoMusicLifecycle.SetGamePaused(paused);
            // Single pause/resume sound source (all pause paths);
            // pool one-shots sound while paused by design.
            SoundBank.Play(paused
                ? SoundBank.Id.UiPause
                : SoundBank.Id.UiResume, .8f);
        }

        private void OnRaceResultsReady(float finishTime)
        {
            // Solo/elimination modes define their own final position
            // (medal / drift score / elimination outcome).
            var position = modeController != null
                ? modeController.ResolveFinalPosition(race.Position, finishTime)
                : race.Position;
            CairoMusicLifecycle.PlayFinish(position <= 1);
            if (resultsSettled)
                return;
            resultsSettled = true;

            // Publish the effective position even if settlement throws,
            // so the results panel never falls back to live ranking
            // (1/4 in solo modes, pre-elimination order in Elimination).
            race.PublishResultsSummary(
                position, (modeController?.Mode?.RivalCount ?? 3) + 1, 0, 0);
            try
            {
                var nodeId = PlayerProfileStore.CurrentDefinition.Node.Id;
                var multiplier = race.HasPlayerFinishRewardSnapshot
                    ? race.PlayerFinishRewardSnapshot.RewardMultiplier
                    : 1d;
                // One claim id for the whole settlement: base reward,
                // mode bonus, cup and daily all derive from it, so a
                // re-entry can never half-double-pay.
                var claimTicks = DateTime.UtcNow.Ticks;
                var summary = PlayerProfileStore.SettleRaceResults(
                    position,
                    multiplier,
                    $"race:{nodeId}:{claimTicks}");
                var stageSummary = StageCareerStore.RecordStageResult(
                    currentStage?.Id, position);
                // Mode bests + bonus/cup/daily payouts (idempotent claim
                // ids derived from this settlement).
                var modeSummary = modeController?.RecordOutcome(
                    position, finishTime, $"{nodeId}:{claimTicks}");
                // Displayed earnings = every grant this settlement
                // made (career + race + stage bonus + mode/cup/daily).
                race.PublishResultsSummary(
                    position,
                    (modeController?.Mode?.RivalCount ?? 3) + 1,
                    summary.CoinsGranted + stageSummary.BonusCoinsGranted +
                        (modeSummary?.BonusCoinsGranted ?? 0),
                    summary.SpiritGranted + (modeSummary?.BonusSpiritGranted ?? 0));
                // Reward stingers after the finish stinger.
                if (summary.CoinsGranted +
                        (modeSummary?.BonusCoinsGranted ?? 0) > 0)
                    SoundBank.Play(SoundBank.Id.CoinReward, .8f);
                if (summary.StarsEarned > 0)
                    SoundBank.Play(SoundBank.Id.StarReward, .8f);
                if (stageSummary.NewBestStars > 0 ||
                    !string.IsNullOrEmpty(summary.VehicleUnlockedId))
                    SoundBank.Play(SoundBank.Id.UnlockFanfare, .85f);
                Debug.Log(
                    $"AFAREET_RACE_SETTLED node={summary.NodeId} " +
                    $"stage={stageSummary.StageId} " +
                    $"position={summary.Position} stars={summary.StarsEarned} " +
                    $"stageBestStars={stageSummary.BestStars} " +
                    $"stageNewBestStars={stageSummary.NewBestStars} " +
                    $"totalStars={summary.TotalStars} coins=+{summary.CoinsGranted} " +
                    $"stageBonus=+{stageSummary.BonusCoinsGranted} " +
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
            StageSelectOverlay.Closed -= OnStageSelectClosed;
            MainMenuOverlay.RaceRequested -= OnStageChosen;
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
