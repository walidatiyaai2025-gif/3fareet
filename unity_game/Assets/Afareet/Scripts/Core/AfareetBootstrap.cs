using System;
using Afareet.CareerRuntime;
using Afareet.Race;
using Afareet.UI;
using Afareet.Vehicle;
using Afareet.World;
using UnityEngine;

namespace Afareet.Core
{
    public sealed class AfareetBootstrap : MonoBehaviour
    {
        private const string RootName = "AFAREET_RUNTIME";

        private RaceDirector race;
        private string lastCountdownText = string.Empty;
        private bool resultsSettled;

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
            var vehicleConfig = LoadConfig<ArcadeCarConfig>("Config/ArcadeCarConfig");
            var cameraConfig = LoadConfig<ChaseCameraConfig>("Config/ChaseCameraConfig");
            SetupLighting();
            // Profile/career wiring: load wallet/garage/career, spawn the
            // equipped vehicle, settle results back into the profile.
            PlayerProfileStore.EnsureLoaded();
            var equippedVehicleId = PlayerProfileStore.EquippedVehicleId;
            Debug.Log(
                $"AFAREET_PROFILE_ACTIVE equipped={equippedVehicleId} " +
                $"coins={PlayerProfileStore.Profile.Coins} " +
                $"spirit={PlayerProfileStore.Profile.Spirit} " +
                $"stars={PlayerProfileStore.Career.Stars} " +
                $"node={PlayerProfileStore.CurrentDefinition.Node.Id} verified=false");
            var track = CairoTrackBuilder.Build(transform);
            var player = CarFactory.CreatePlayer(
                track.StartPosition, track.StartRotation, transform, vehicleConfig,
                equippedVehicleId);

            race = gameObject.AddComponent<RaceDirector>();
            race.Configure(player, track);

            for (var i = 0; i < 3; i++)
            {
                var ai = CarFactory.CreateRival(i, track.GridPosition(i + 1), track.StartRotation, transform, vehicleConfig);
                ai.gameObject.AddComponent<AiRacer>().Configure(track.Waypoints, i);
                race.RegisterRival(ai);
            }

            CreateCamera(player.transform, cameraConfig);
            gameObject.AddComponent<PrototypeHud>().Configure(player, race);
            gameObject.AddComponent<UnitySplashOverlay>();

            race.PauseChanged += OnRacePauseChanged;
            race.ResultsReady += OnRaceResultsReady;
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
                Debug.Log(
                    $"AFAREET_RACE_SETTLED node={summary.NodeId} " +
                    $"position={summary.Position} stars={summary.StarsEarned} " +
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

        private static void CreateCamera(Transform target, ChaseCameraConfig config)
        {
            var cameraObject = new GameObject("Racing Camera");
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
