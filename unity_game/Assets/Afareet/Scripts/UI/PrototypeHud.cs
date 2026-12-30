using Afareet.Race;
using Afareet.UI.Content;
using Afareet.UI.Menu;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using UnityEngine;

namespace Afareet.UI
{
    public sealed class PrototypeHud : MonoBehaviour
    {
        private ArcadeCarController player;
        private RaceDirector race;
        private GUIStyle title;
        private GUIStyle button;
        private GUIStyle activeButton;
        private GUIStyle micro;
        private Texture2D purple;
        private Texture2D gold;
        private Texture2D white;
        private Texture2D darkOverlay;
        // g95 glass: translucent dark fill + neon rim, drawn as two
        // stacked quads (IMGUI has no rounded/rimmed box primitive).
        private Texture2D glass;
        private Texture2D glassActive;
        // Dark backing behind touch-button labels: translucent glass
        // alone washed white text out over bright road, leaving what
        // read as unlabeled squares (playtest video defect).
        private Texture2D labelBacking;
        private Texture2D rim;
        private Texture2D rimActive;
        private bool recoverVisible;
        private float canvasScale;
        private float canvasWidth;
        private float canvasHeight;
        private float safeLeft;
        private float safeRight;
        private float safeTop;
        private float safeBottom;
        private Quaternion motionBaselineAttitude;
        private ScreenOrientation motionBaselineOrientation;
        private bool hasMotionBaseline;
        private float smoothedTiltSteer;
        private float smoothedTiltThrottle;
        private float steerInput;
        private float throttleInput;
        private bool driftInput;
        private bool nitroInput;
        private bool brakeInput;
        private bool brakeReverseInput;
        private bool leftTouchHeld;
        private bool rightTouchHeld;
        private RaceHudLayoutPolicy.TouchButtonLayout touchLayout;

        private bool MotionDrivingAvailable =>
            Application.isMobilePlatform && SystemInfo.supportsGyroscope;

        private bool MotionDrivingActive =>
            MotionDrivingAvailable && hasMotionBaseline;

        public void Configure(ArcadeCarController playerCar, RaceDirector director)
        {
            player = playerCar;
            race = director;
        }

        private void Awake()
        {
            purple = Solid(new Color(.48f, .035f, .9f, .94f));
            gold = Solid(new Color(1f, .55f, .05f, .96f));
            white = Solid(Color.white);
            darkOverlay = Solid(new Color(0f, 0f, .02f, .72f));
            glass = Solid(new Color(.02f, .015f, .06f,
                RaceHudLayoutPolicy.GlassAlpha));
            glassActive = Solid(new Color(1f, .45f, .05f,
                RaceHudLayoutPolicy.GlassActiveAlpha));
            rim = Solid(new Color(.35f, .75f, 1f,
                RaceHudLayoutPolicy.RimAlpha));
            rimActive = Solid(new Color(1f, .72f, .2f, .95f));
            labelBacking = Solid(new Color(0f, 0f, .03f, .45f));

            if (Application.isMobilePlatform && SystemInfo.supportsGyroscope)
            {
                Input.gyro.enabled = true;
                Input.gyro.updateInterval = 1f / 60f;
            }
        }

        private void Update()
        {
            if (player == null || race == null) return;
            UpdateCanvasMetrics();
            ResetInput();
            if (!race.IsStarted)
            {
                InvalidateMotionCalibration();
                ForwardPlayerInput(0f, 0f, false, false, true);
                ReadStartInput();
                return;
            }

            if (race.IsPaused || race.Phase == RaceRoundPhase.Results)
            {
                InvalidateMotionCalibration();
                ForwardPlayerInput(0f, 0f, false, false, true);
                return;
            }

            // Frozen clock while unpaused = photo mode owns the screen:
            // touch controls must neither draw under its panel nor take
            // steering taps meant for CAPTURE/EXIT/orbit drags.
            if (Time.timeScale == 0f)
            {
                ForwardPlayerInput(0f, 0f, false, false, true);
                return;
            }

            ApplyMotionControls();
            recoverVisible = RaceUiPresentationPolicy.RecoverVisible(
                race.Phase, race.IsPaused, race.IsPlayerWrongWay,
                race.RaceTime, player.SpeedKph);
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) continue;

                var point = ToCanvas(touch.position);
                if (recoverVisible && touch.phase == TouchPhase.Began && RecoverRect().Contains(point))
                {
                    RecoverPlayer();
                    continue;
                }

                ApplyPointer(point);
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            var mousePoint = ToCanvas(Input.mousePosition);
            if (recoverVisible && Input.GetMouseButtonDown(0) && RecoverRect().Contains(mousePoint))
                RecoverPlayer();
            else if (Input.GetMouseButton(0))
                ApplyPointer(mousePoint);
#endif
            // Holding both steer buttons cancels steering instead of
            // depending on touch-report order (multi-touch hardening).
            if (RaceHudLayoutPolicy.ResolveSteerDirection(leftTouchHeld, rightTouchHeld) == 0 &&
                (leftTouchHeld || rightTouchHeld))
                steerInput = 0f;

            if (brakeReverseInput)
                MobileDriveInputPolicy.ResolveBrakeReverse(player.SpeedKph, out throttleInput, out brakeInput);

            ForwardPlayerInput(throttleInput, steerInput, driftInput, nitroInput, brakeInput);
        }

        private void ReadStartInput()
        {
            // Stage select covers the start button; its taps must not
            // launch the race underneath.
            if (StageSelectOverlay.IsShowing || UnitySplashOverlay.IsShowing ||
                MainMenuOverlay.IsShowing)
                return;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began && StartRect().Contains(ToCanvas(touch.position))) StartRace();
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0) && StartRect().Contains(ToCanvas(Input.mousePosition))) StartRace();
#endif
        }

        private void StartRace()
        {
            AudioSettings.RequestUiSound(SoundBank.Id.UiConfirm);
            CalibrateMotionInput();
            ResetInput();
            race.StartRace();
        }

        private void ApplyMotionControls()
        {
            // Content settings: TouchOnly ignores gyro steering entirely.
            if (!ControlSettings.TiltSteeringAllowed)
            {
                InvalidateMotionCalibration();
                return;
            }
            if (!MotionDrivingAvailable)
            {
                InvalidateMotionCalibration();
                return;
            }

            if (!hasMotionBaseline)
                CalibrateMotionInput();
            if (!hasMotionBaseline)
                return;

            RecalibrateIfLandscapeOrientationChanged();

            // Steering must represent a steering-wheel rotation, not device translation.
            // Input.acceleration reports linear acceleration and caused forward/back phone
            // movement to leak into left/right steering on the physical ALI-NX1 device.
            // Use the relative gyroscope attitude and isolate only twist around the screen
            // normal (device Z). Pitch/yaw/translation therefore cannot become steering.
            var currentAttitude = MobileDriveInputPolicy.GyroToUnity(Input.gyro.attitude);
            var steeringWheelDegrees = MobileDriveInputPolicy.ResolveSteeringWheelDeltaDegrees(
                motionBaselineAttitude,
                currentAttitude);

            var tiltSteerTarget = ControlSettings.ApplySensitivity(
                MobileDriveInputPolicy.ResolveSteeringWheelInput(
                    steeringWheelDegrees),
                ControlSettings.TiltSensitivity);

            // Motion controls steer only, and even then only when the
            // player opted into a tilt mode. Throttle is ZERO unless
            // auto-accelerate was explicitly enabled in settings: the
            // old unconditional 0.92 cruise drove the car by itself.
            var tiltThrottleTarget = MobileDriveInputPolicy
                .ResolveCruiseThrottle(ControlSettings.AutoAccelerate);
            // Wash out a crooked calibration / gyro drift so the car
            // stops pulling to one fixed side; deliberate tilts beyond
            // the recentre window are untouched. Touch-held frames are
            // skipped by the caller ordering (buttons override after).
            motionBaselineAttitude = MobileDriveInputPolicy
                .RecentreBaseline(motionBaselineAttitude,
                    currentAttitude, steeringWheelDegrees,
                    Time.unscaledDeltaTime);
            smoothedTiltSteer = MobileDriveInputPolicy.SmoothTiltSteer(
                smoothedTiltSteer,
                tiltSteerTarget,
                Time.unscaledDeltaTime);
            smoothedTiltThrottle = MobileDriveInputPolicy.SmoothTiltThrottle(
                smoothedTiltThrottle,
                tiltThrottleTarget,
                Time.unscaledDeltaTime);

            steerInput = smoothedTiltSteer;
            throttleInput = smoothedTiltThrottle;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || !MotionDrivingAvailable || race == null)
                return;
            if (!race.IsStarted || race.IsPaused || race.Phase == RaceRoundPhase.Results)
                return;

            CalibrateMotionInput();
        }

        private void CalibrateMotionInput()
        {
            smoothedTiltSteer = 0f;
            smoothedTiltThrottle = 0f;

            if (!MotionDrivingAvailable)
            {
                hasMotionBaseline = false;
                return;
            }

            if (!Input.gyro.enabled)
                Input.gyro.enabled = true;

            motionBaselineAttitude = MobileDriveInputPolicy.GyroToUnity(Input.gyro.attitude);
            motionBaselineOrientation = Screen.orientation;
            hasMotionBaseline = true;
        }

        private void RecalibrateIfLandscapeOrientationChanged()
        {
            var orientation = Screen.orientation;
            if (orientation == motionBaselineOrientation)
                return;
            if (orientation != ScreenOrientation.LandscapeLeft &&
                orientation != ScreenOrientation.LandscapeRight)
                return;

            CalibrateMotionInput();
        }

        private void InvalidateMotionCalibration()
        {
            hasMotionBaseline = false;
            smoothedTiltSteer = 0f;
            smoothedTiltThrottle = 0f;
        }

        private void OnGUI()
        {
            if (player == null || race == null) return;
            EnsureStyles();
            UpdateCanvasMetrics();
            GUI.matrix = Matrix4x4.Scale(Vector3.one * canvasScale);

            var w = canvasWidth;
            var h = canvasHeight;
            var left = safeLeft;
            var right = w - safeRight;
            var top = safeTop;
            var bottom = h - safeBottom;
            var centerX = left + (right - left) * .5f;
            var centerY = top + (bottom - top) * .5f;

            // Telemetry (position/time/speed/spirit) is owned by the uGUI
            // ProductionRaceHud. Drawing it here too stacked two HUDs and
            // buried the touch row under duplicate panels (U3D-UI-001).

            if (!race.IsStarted)
            {
                GUI.DrawTexture(new Rect(0f, 0f, w, h), darkOverlay);
                GUI.DrawTexture(new Rect(centerX - 190, centerY - 174, 380, 4), purple);
                GUI.DrawTexture(new Rect(centerX - 68, centerY - 174, 136, 4), gold);
                DrawFittedLabel(new Rect(centerX - 260, centerY - 148, 520, 44), "3FAREET // CAIRO NIGHT RUN", title, 32);
                DrawFittedLabel(new Rect(centerX - 210, centerY - 102, 420, 28), "THE KING ENTERS THE SPIRIT CIRCUIT", micro, 16);
                GUI.Box(StartRect(), RuntimeLocalization.Text("start"), activeButton);
                DrawFittedLabel(new Rect(centerX - 280, centerY + 66, 560, 38), "HOLD PHONE COMFORTABLY, THEN START", micro, 16);
                return;
            }

            if (!string.IsNullOrEmpty(race.CountdownText))
            {
                title.fontSize = 30;
                GUI.Label(new Rect(centerX - 130, top + (bottom - top) * .22f, 260, 64), race.CountdownText, title);
            }

            if (race.IsPaused || race.Phase == RaceRoundPhase.Results) return;
            if (Time.timeScale == 0f) return; // photo mode owns the screen
            DrawTouchControls();
            // Debug readout: Editor only (never a player/trial build).
            if (RaceHudLayoutPolicy.DebugOverlayVisible(Application.isEditor, Debug.isDebugBuild, false))
                GUI.Label(new Rect(left + 8, bottom - 24, 420, 20),
                    $"dbg phase={race.Phase} spirit={player.NitroEnergy:0.00} speed={player.SpeedKph:0}", micro);
        }

        private void DrawTouchControls()
        {
            // Explicit LEFT/RIGHT/GO controls are always available and
            // override any opt-in tilt steering in the same frame.
            // Drawn visuals are the small glass rects; input (ApplyPointer
            // / recover check) uses the padded hit rects.
            if (ControlSettings.SteeringButtonsVisible)
            {
                DrawSteerButton(Offset(touchLayout.LeftVisual), -1,
                    RuntimeLocalization.Text("left"), steerInput < 0f);
                DrawSteerButton(Offset(touchLayout.RightVisual), 1,
                    RuntimeLocalization.Text("right"), steerInput > 0f);
            }
            // Two lines ("BRAKE" / "REV") so the label fits at full
            // size instead of shrinking to illegibility on one line.
            DrawTouchButton(Offset(touchLayout.BrakeReverseVisual),
                RuntimeLocalization.Text("brake_rev").Replace(" / ", "\n"),
                brakeReverseInput);
            if (recoverVisible)
                DrawTouchButton(Offset(touchLayout.RecoverVisual), RuntimeLocalization.Text("recover"), false);
            DrawTouchButton(Offset(touchLayout.DriftVisual), RuntimeLocalization.Text("drift"), player.IsDrifting);
            // Action label only: the spirit percent readout lives solely
            // on the gauge (three SPIRIT readouts was playtest clutter).
            // Gold only while nitro is actually firing, so a press that
            // cannot activate is visibly different from a real drain.
            // NOTE for Arabic shaping (worker3): label string unchanged.
            DrawTouchButton(Offset(touchLayout.NitroVisual),
                RuntimeLocalization.Text("spirit"),
                player.NitroActive);
            DrawTouchButton(Offset(touchLayout.ThrottleVisual), RuntimeLocalization.Text("go"), throttleInput > 0f);

            // No drive-mode caption: "HYBRID DRIVE" text was pure clutter
            // over the road; the buttons themselves show the mode.
        }

        private void ApplyPointer(Vector2 point)
        {
            // ApplyMotionControls runs before pointer processing each frame. Therefore these
            // explicit touch controls are a deterministic immediate override while tilt keeps
            // working whenever the driver releases the buttons.
            if (ControlSettings.SteeringButtonsVisible && LeftRect().Contains(point)) { leftTouchHeld = true; steerInput = ControlSettings.ApplySensitivity(MobileDriveInputPolicy.ResolveTouchSteer(-1f), ControlSettings.TouchSensitivity); }
            if (ControlSettings.SteeringButtonsVisible && RightRect().Contains(point)) { rightTouchHeld = true; steerInput = ControlSettings.ApplySensitivity(MobileDriveInputPolicy.ResolveTouchSteer(1f), ControlSettings.TouchSensitivity); }
            if (ThrottleRect().Contains(point)) throttleInput = 1f;

            if (BrakeReverseRect().Contains(point)) brakeReverseInput = true;
            if (DriftRect().Contains(point)) driftInput = true;
            if (NitroRect().Contains(point)) nitroInput = true;
        }

        // One input funnel: controller + handling adapter always see the
        // same held buttons (drift button = handbrake in the AAA model).
        // The adapter also reads the controller's raw inputs as a
        // fallback, so desktop keys work without this forwarding.
        private void ForwardPlayerInput(
            float throttle, float steer, bool drift, bool nitro, bool brake)
        {
            player.SetPlayerInput(throttle, steer, drift, nitro, brake);
            var handling = player.HandlingAdapter;
            if (handling != null)
            {
                handling.SetHandbrakeInput(drift);
                handling.SetNitroInput(nitro);
            }
        }

        private void RecoverPlayer()
        {
            ResetInput();
            InvalidateMotionCalibration();
            ForwardPlayerInput(0f, 0f, false, false, false);
            player.ResetToSpawn();
        }

        private void ResetInput()
        {
            steerInput = 0f;
            throttleInput = 0f;
            driftInput = false;
            nitroInput = false;
            brakeInput = false;
            brakeReverseInput = false;
            leftTouchHeld = false;
            rightTouchHeld = false;
        }

        private Vector2 ToCanvas(Vector2 screenPoint) => new(screenPoint.x / canvasScale, (Screen.height - screenPoint.y) / canvasScale);

        private void UpdateCanvasMetrics()
        {
            canvasScale = Mathf.Max(.5f, Mathf.Min(Screen.width / 1280f, Screen.height / 720f));
            canvasWidth = Screen.width / canvasScale;
            canvasHeight = Screen.height / canvasScale;

            var safe = Screen.safeArea;
            safeLeft = safe.xMin / canvasScale;
            safeRight = (Screen.width - safe.xMax) / canvasScale;
            safeTop = (Screen.height - safe.yMax) / canvasScale;
            safeBottom = safe.yMin / canvasScale;

            var usableWidth = canvasWidth - safeLeft - safeRight - RaceHudLayoutPolicy.EdgeMargin * 2f;
            var rowY = canvasHeight - safeBottom
                - RaceHudLayoutPolicy.TouchRowBottom - RaceHudLayoutPolicy.TouchRowHeight;
            touchLayout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(usableWidth, rowY);
        }

        private Rect LeftRect() => Offset(touchLayout.Left);
        private Rect RightRect() => Offset(touchLayout.Right);
        private Rect BrakeReverseRect() => Offset(touchLayout.BrakeReverse);
        private Rect RecoverRect() => Offset(touchLayout.Recover);
        private Rect DriftRect() => Offset(touchLayout.Drift);
        private Rect NitroRect() => Offset(touchLayout.Nitro);
        private Rect ThrottleRect() => Offset(touchLayout.Throttle);

        private Rect Offset(Rect rect) => new(rect.x + safeLeft + RaceHudLayoutPolicy.EdgeMargin, rect.y, rect.width, rect.height);

        /// <summary>Steering button: drawn chevron icon PLUS a text
        /// label (LEFT/RIGHT), so it never reads as an unlabeled square
        /// even if one of the two fails to render. The chevron is
        /// stepped quads along each arm — no GUIUtility.RotateAroundPivot,
        /// whose pivot math under the scaled GUI.matrix could throw the
        /// bars off the button on device. Direction is physical (left
        /// button points left) in both locales.</summary>
        private void DrawSteerButton(
            Rect rect, int direction, string label, bool active)
        {
            DrawGlass(rect, active);
            var center = new Vector2(rect.center.x, rect.y + rect.height * .38f);
            var tip = new Vector2(center.x + direction * 18f, center.y);
            var previousColor = GUI.color;
            GUI.color = Color.white;
            foreach (var sign in new[] { -1f, 1f })
            {
                var end = new Vector2(center.x - direction * 15f,
                    center.y + sign * 20f);
                const int steps = 9;
                for (var i = 0; i <= steps; i++)
                {
                    var point = Vector2.Lerp(tip, end, i / (float)steps);
                    GUI.DrawTexture(
                        new Rect(point.x - 5f, point.y - 5f, 10f, 10f), white);
                }
            }
            GUI.color = previousColor;
            DrawButtonLabel(
                new Rect(rect.x, rect.y + rect.height * .58f,
                    rect.width, rect.height * .42f), label);
        }

        private void DrawGlass(Rect rect, bool active)
        {
            GUI.DrawTexture(rect, active ? rimActive : rim);
            GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f,
                rect.width - 4f, rect.height - 4f),
                active ? glassActive : glass);
            // Contrast backing so labels stay readable over bright road.
            GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f,
                rect.width - 4f, rect.height - 4f), labelBacking);
        }

        private void DrawTouchButton(Rect rect, string label, bool active)
        {
            DrawGlass(rect, active);
            DrawButtonLabel(rect, label);
        }

        /// <summary>Touch-button text with a dark shadow pass: white on
        /// translucent glass alone washes out over sunlit asphalt.</summary>
        private void DrawButtonLabel(Rect rect, string label)
        {
            if (string.IsNullOrEmpty(label))
                return;
            button.fontSize = RaceHudLayoutPolicy.FitFontSize(
                label, rect.width, RaceHudLayoutPolicy.TouchButtonBaseFontSize);
            var previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, .85f);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f,
                rect.width, rect.height), label, button);
            GUI.color = previousColor;
            GUI.Label(rect, label, button);
        }

        private static void DrawFittedLabel(Rect rect, string label, GUIStyle style, int baseFontSize)
        {
            style.fontSize = RaceHudLayoutPolicy.FitFontSize(label, rect.width, baseFontSize, 10);
            GUI.Label(rect, label, style);
        }

        private Rect StartRect()
        {
            var usableWidth = canvasWidth - safeLeft - safeRight - RaceHudLayoutPolicy.EdgeMargin * 2f;
            var usableHeight = canvasHeight - safeTop - safeBottom;
            return new Rect(safeLeft + usableWidth * .5f - 140, safeTop + usableHeight * .5f - 36, 280, 72);
        }

        private void EnsureStyles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 38, wordWrap = false, clipping = TextClipping.Clip, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            micro = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, wordWrap = false, clipping = TextClipping.Clip, fontStyle = FontStyle.Bold, normal = { textColor = new Color(.86f, .92f, 1f) } };
            button = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = RaceHudLayoutPolicy.TouchButtonBaseFontSize, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 2, 2), normal = { textColor = Color.white } };
            activeButton = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(4, 4, 4, 4), normal = { textColor = Color.black, background = gold } };
        }

        private static Texture2D Solid(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
