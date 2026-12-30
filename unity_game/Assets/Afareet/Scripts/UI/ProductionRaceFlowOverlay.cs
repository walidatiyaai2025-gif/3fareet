using Afareet.CareerRuntime;
using Afareet.Rendering;
using Afareet.Vehicle.Handling;
using Afareet.Race;
using Afareet.UI.Menu;
using Afareet.Vehicle;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI
{
    public sealed class ProductionRaceFlowOverlay : MonoBehaviour
    {
        private RaceDirector race;
        private RectTransform safeRoot;
        private RectTransform pauseButtonRect;
        private RectTransform resumeButtonRect;
        private RectTransform restartButtonRect;
        private GameObject pausePanel;
        private GameObject resultsPanel;
        private Text pauseButtonLabel;
        private Text pauseTitle;
        private Text resumeLabel;
        private Text resultsTitle;
        private Text positionLabel;
        private Text timeLabel;
        private Text restartLabel;
        private Text masterLabel;
        private Text musicLabel;
        private Text sfxLabel;
        private Text muteLabel;
        private Text vehicleLabel;
        private Text walletLabel;
        private Text resultsWalletLabel;
        private Text resultsStarsLabel;
        private RectTransform masterTrack;
        private RectTransform musicTrack;
        private RectTransform sfxTrack;
        private RectTransform masterFill;
        private RectTransform musicFill;
        private RectTransform sfxFill;
        private RectTransform muteButtonRect;
        private RectTransform vehicleButtonRect;
        private RectTransform pauseStagesButtonRect;
        private RectTransform pauseRestartButtonRect;
        private Text pauseRestartLabel;
        private Text resultsEarnedLabel;
        private RectTransform resultsStagesButtonRect;
        private Text pauseStagesLabel;
        private Text resultsStagesLabel;
        private Text hapticsLabel;
        private Text hapticsButtonLabel;
        private Text qualityLabel;
        private Text handlingLabel;
        private RectTransform hapticsTrack;
        private RectTransform hapticsFill;
        private RectTransform hapticsButtonRect;
        private RectTransform qualityButtonRect;
        private RectTransform handlingButtonRect;
        private const float SliderTrackWidth = 340f;
        private Rect lastSafeArea;
        private int lastScreenWidth;
        private int lastScreenHeight;
        private AfareetLocale lastLabelLocale;
        private bool labelsInitialized;
        private float nextResolveScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<ProductionRaceFlowOverlay>() != null) return;
            var host = new GameObject("AFAREET RACE FLOW OVERLAY");
            DontDestroyOnLoad(host);
            host.AddComponent<ProductionRaceFlowOverlay>();
        }

        private void Update()
        {
            if (!ResolveRuntime()) return;
            if (safeRoot == null) BuildUi();

            ApplySafeArea();
            HandleKeyboard();
            HandlePointerInput();
            RefreshPresentation();
        }

        private bool ResolveRuntime()
        {
            if (race == null && Time.unscaledTime >= nextResolveScan)
            {
                nextResolveScan = Time.unscaledTime + 0.25f;
                race = FindFirstObjectByType<RaceDirector>();
            }
            return race != null;
        }

        private void BuildUi()
        {
            var canvasObject = new GameObject("Race Flow Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = .5f;

            safeRoot = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safeRoot.SetParent(canvasObject.transform, false);
            safeRoot.anchorMin = Vector2.zero;
            safeRoot.anchorMax = Vector2.one;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;

            // g95: small 48x40 pause ICON in the single top-right row,
            // right of PHOTO, right of the time chip (was a 150x56
            // PAUSE slab stacked under the clock). Hit area is padded
            // in ContainsPause to RaceHudLayoutPolicy.PauseButtonRect.
            pauseButtonRect = CreateButtonVisual(
                safeRoot,
                "Pause Button",
                new Vector2(1f, 1f),
                new Vector2(-12f, RaceHudLayoutPolicy.PauseButtonTopOffset),
                new Vector2(48f, RaceHudLayoutPolicy.PauseButtonHeight),
                out pauseButtonLabel);
            pauseButtonRect.GetComponent<Image>().color =
                new Color(.02f, .015f, .06f, RaceHudLayoutPolicy.GlassAlpha);
            pauseButtonLabel.text = string.Empty;
            foreach (var barX in new[] { -7f, 7f })
            {
                var bar = new GameObject("Pause Bar",
                    typeof(RectTransform), typeof(Image))
                    .GetComponent<Image>();
                bar.transform.SetParent(pauseButtonRect, false);
                bar.rectTransform.anchorMin = bar.rectTransform.anchorMax =
                    new Vector2(.5f, .5f);
                bar.rectTransform.pivot = new Vector2(.5f, .5f);
                bar.rectTransform.anchoredPosition = new Vector2(barX, 0f);
                bar.rectTransform.sizeDelta = new Vector2(5f, 18f);
                bar.color = Color.white;
                bar.raycastTarget = false;
            }

            pausePanel = CreateCenteredPanel("Pause Panel", new Vector2(620f, 664f), out var pauseRoot);
            pauseTitle = CreateText(pauseRoot, "Pause Title", new Vector2(0f, 294f), new Vector2(440f, 52f), 34, FontStyle.Bold);
            walletLabel = CreateText(pauseRoot, "Wallet", new Vector2(0f, 254f), new Vector2(500f, 36f), 20, FontStyle.Bold);
            masterTrack = CreateSliderRow(pauseRoot, "Master Volume", 208f, out masterLabel, out masterFill);
            musicTrack = CreateSliderRow(pauseRoot, "Music Volume", 160f, out musicLabel, out musicFill);
            sfxTrack = CreateSliderRow(pauseRoot, "Sfx Volume", 112f, out sfxLabel, out sfxFill);
            hapticsTrack = CreateSliderRow(pauseRoot, "Haptics Intensity", 64f, out hapticsLabel, out hapticsFill);
            muteButtonRect = CreateButtonVisual(
                pauseRoot, "Mute Button", new Vector2(.5f, .5f),
                new Vector2(-202f, 2f), new Vector2(192f, 54f), out muteLabel);
            vehicleButtonRect = CreateButtonVisual(
                pauseRoot, "Vehicle Button", new Vector2(.5f, .5f),
                new Vector2(0f, 2f), new Vector2(192f, 54f), out vehicleLabel);
            hapticsButtonRect = CreateButtonVisual(
                pauseRoot, "Haptics Button", new Vector2(.5f, .5f),
                new Vector2(202f, 2f), new Vector2(192f, 54f), out hapticsButtonLabel);
            qualityButtonRect = CreateButtonVisual(
                pauseRoot, "Quality Button", new Vector2(.5f, .5f),
                new Vector2(-152f, -64f), new Vector2(292f, 54f), out qualityLabel);
            handlingButtonRect = CreateButtonVisual(
                pauseRoot, "Handling Button", new Vector2(.5f, .5f),
                new Vector2(152f, -64f), new Vector2(292f, 54f), out handlingLabel);
            resumeButtonRect = CreateButtonVisual(
                pauseRoot,
                "Resume Button",
                new Vector2(.5f, .5f),
                new Vector2(0f, -128f),
                new Vector2(300f, 62f),
                out resumeLabel);
            pauseRestartButtonRect = CreateButtonVisual(
                pauseRoot,
                "Pause Restart Button",
                new Vector2(.5f, .5f),
                new Vector2(0f, -198f),
                new Vector2(300f, 62f),
                out pauseRestartLabel);
            pauseStagesButtonRect = CreateButtonVisual(
                pauseRoot,
                "Pause Stages Button",
                new Vector2(.5f, .5f),
                new Vector2(0f, -268f),
                new Vector2(300f, 62f),
                out pauseStagesLabel);

            resultsPanel = CreateCenteredPanel("Results Panel", new Vector2(700f, 440f), out var resultsRoot);
            resultsTitle = CreateText(resultsRoot, "Results Title", new Vector2(0f, 158f), new Vector2(480f, 58f), 32, FontStyle.Bold);
            positionLabel = CreateText(resultsRoot, "Position", new Vector2(0f, 92f), new Vector2(440f, 46f), 24, FontStyle.Bold);
            timeLabel = CreateText(resultsRoot, "Finish Time", new Vector2(0f, 44f), new Vector2(440f, 46f), 24, FontStyle.Bold);
            // Earned-this-race stars are shown separately from wallet totals:
            // previously only totals were shown, so a 4th-place finish read
            // "STARS 0" with no explanation and looked like a broken reward.
            resultsStarsLabel = CreateText(resultsRoot, "Stars Earned", new Vector2(0f, -10f), new Vector2(500f, 60f), 24, FontStyle.Bold);
            resultsEarnedLabel = CreateText(resultsRoot, "Results Earned", new Vector2(0f, -58f), new Vector2(560f, 40f), 22, FontStyle.Bold);
            resultsWalletLabel = CreateText(resultsRoot, "Results Wallet", new Vector2(0f, -96f), new Vector2(520f, 36f), 18, FontStyle.Bold);
            restartButtonRect = CreateButtonVisual(
                resultsRoot,
                "Restart Button",
                new Vector2(.5f, .5f),
                new Vector2(-160f, -140f),
                new Vector2(300f, 68f),
                out restartLabel);
            resultsStagesButtonRect = CreateButtonVisual(
                resultsRoot,
                "Results Stages Button",
                new Vector2(.5f, .5f),
                new Vector2(160f, -140f),
                new Vector2(300f, 68f),
                out resultsStagesLabel);

            pausePanel.SetActive(false);
            resultsPanel.SetActive(false);
        }

        // Manual slider row (track + fill) driven by the same pointer
        // handling as the buttons: the runtime has no EventSystem, so
        // uGUI Slider dragging would be dead. Values persist through
        // AudioSettings setters on every change.
        private RectTransform CreateSliderRow(
            Transform parent, string name, float y, out Text label, out RectTransform fill)
        {
            label = CreateText(parent, name + " Label", new Vector2(-205f, y), new Vector2(150f, 36f), 18, FontStyle.Bold);
            var track = new GameObject(name + " Track", typeof(RectTransform), typeof(Image))
                .GetComponent<Image>();
            track.transform.SetParent(parent, false);
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = new Vector2(.5f, .5f);
            track.rectTransform.pivot = new Vector2(.5f, .5f);
            track.rectTransform.anchoredPosition = new Vector2(75f, y);
            track.rectTransform.sizeDelta = new Vector2(SliderTrackWidth, 28f);
            track.color = new Color(.08f, .05f, .16f, .96f);
            track.raycastTarget = false;

            var fillImage = new GameObject(name + " Fill", typeof(RectTransform), typeof(Image))
                .GetComponent<Image>();
            fillImage.transform.SetParent(track.transform, false);
            fill = fillImage.rectTransform;
            fill.anchorMin = fill.anchorMax = new Vector2(0f, .5f);
            fill.pivot = new Vector2(0f, .5f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = new Vector2(SliderTrackWidth, 28f);
            fillImage.color = new Color(.52f, .03f, 1f, .96f);
            fillImage.raycastTarget = false;
            return track.rectTransform;
        }

        private GameObject CreateCenteredPanel(string name, Vector2 size, out RectTransform root)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(safeRoot, false);
            root = panel.GetComponent<RectTransform>();
            root.anchorMin = root.anchorMax = new Vector2(.5f, .5f);
            root.pivot = new Vector2(.5f, .5f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = size;

            var image = panel.GetComponent<Image>();
            image.color = new Color(.012f, .008f, .035f, .96f);
            image.raycastTarget = false;

            var accent = new GameObject("Spirit Accent", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            accent.transform.SetParent(root, false);
            accent.rectTransform.anchorMin = new Vector2(0f, 1f);
            accent.rectTransform.anchorMax = new Vector2(1f, 1f);
            accent.rectTransform.pivot = new Vector2(.5f, 1f);
            accent.rectTransform.anchoredPosition = Vector2.zero;
            accent.rectTransform.sizeDelta = new Vector2(0f, 6f);
            accent.color = new Color(.52f, .03f, 1f, 1f);
            accent.raycastTarget = false;
            return panel;
        }

        private static RectTransform CreateButtonVisual(
            Transform parent,
            string name,
            Vector2 anchor,
            Vector2 offset,
            Vector2 size,
            out Text label)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = anchor;
            image.rectTransform.pivot = anchor;
            image.rectTransform.anchoredPosition = offset;
            image.rectTransform.sizeDelta = size;
            image.color = new Color(.42f, .025f, .82f, .96f);
            image.raycastTarget = false;

            label = CreateText(image.transform, name + " Label", Vector2.zero, size - new Vector2(18f, 12f), 22, FontStyle.Bold);
            return image.rectTransform;
        }

        private static Text CreateText(
            Transform parent,
            string name,
            Vector2 anchoredPosition,
            Vector2 size,
            int fontSize,
            FontStyle style)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(.5f, .5f);
            text.rectTransform.pivot = new Vector2(.5f, .5f);
            text.rectTransform.anchoredPosition = anchoredPosition;
            text.rectTransform.sizeDelta = size;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = RaceHudLayoutPolicy.ScaledFontSize(fontSize, RaceHudLayoutPolicy.MinimumTextScale);
            text.resizeTextMaxSize = fontSize;
            text.raycastTarget = false;
            return text;
        }

        private void HandleKeyboard()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            if (!Input.GetKeyDown(KeyCode.Escape) && !Input.GetKeyDown(KeyCode.P)) return;
            if (RaceUiPresentationPolicy.CanPause(race.Phase, race.IsPaused))
                race.SetPaused(true);
            else if (RaceUiPresentationPolicy.CanResume(race.Phase, race.IsPaused))
                race.SetPaused(false);
#endif
        }

        private void HandlePointerInput()
        {
            // Stage select / splash sit above this overlay; their taps
            // are not ours.
            if (StageSelectOverlay.IsShowing || UnitySplashOverlay.IsShowing ||
                MainMenuOverlay.IsShowing)
                return;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began) HandlePoint(touch.position);
                else if (touch.phase == TouchPhase.Moved ||
                         touch.phase == TouchPhase.Stationary)
                    HandleSliderDrag(touch.position);
            }

#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0)) HandlePoint(Input.mousePosition);
            else if (Input.GetMouseButton(0)) HandleSliderDrag(Input.mousePosition);
#endif
        }

        private void HandlePoint(Vector2 screenPoint)
        {
            if (HandleSliderDrag(screenPoint))
                return;

            if (RaceUiPresentationPolicy.CanPause(race.Phase, race.IsPaused) && ContainsPause(screenPoint))
            {
                // Pause sound fires from Bootstrap's PauseChanged hook.
                race.SetPaused(true);
                return;
            }

            if (race.IsPaused && Contains(muteButtonRect, screenPoint))
            {
                AudioSettings.SetMuted(!AudioSettings.Muted);
                AudioSettings.RequestUiClick();
                return;
            }

            if (race.IsPaused && Contains(vehicleButtonRect, screenPoint))
            {
                // Garage equip: applies to the next race spawn; the car
                // already on track keeps its livery until then.
                PlayerProfileStore.EquipNextOwnedVehicle();
                AudioSettings.RequestUiSound(SoundBank.Id.UiEquip);
                return;
            }

            if (race.IsPaused && Contains(hapticsButtonRect, screenPoint))
            {
                HapticsSettings.SetEnabled(!HapticsSettings.Enabled);
                AudioSettings.RequestUiClick();
                if (HapticsSettings.Enabled) Haptics.UiTap();
                return;
            }

            if (race.IsPaused && Contains(qualityButtonRect, screenPoint))
            {
                CycleQuality();
                AudioSettings.RequestUiClick();
                return;
            }

            if (race.IsPaused && Contains(handlingButtonRect, screenPoint))
            {
                ToggleHandlingAuthority();
                AudioSettings.RequestUiClick();
                return;
            }

            if (RaceUiPresentationPolicy.CanResume(race.Phase, race.IsPaused) && Contains(resumeButtonRect, screenPoint))
            {
                // Resume sound fires from Bootstrap's PauseChanged hook.
                race.SetPaused(false);
                return;
            }

            if (race.IsPaused && Contains(pauseRestartButtonRect, screenPoint))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiConfirm);
                race.RestartRace();
                return;
            }

            if (race.IsPaused && Contains(pauseStagesButtonRect, screenPoint))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiBack);
                StageSelectOverlay.Show(canClose: true);
                return;
            }

            if (RaceUiPresentationPolicy.CanRestart(race.Phase) &&
                Contains(resultsStagesButtonRect, screenPoint))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiBack);
                StageSelectOverlay.Show(canClose: true);
                return;
            }

            if (RaceUiPresentationPolicy.CanRestart(race.Phase) && Contains(restartButtonRect, screenPoint))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiConfirm);
                race.RestartRace();
            }
        }

        private bool HandleSliderDrag(Vector2 screenPoint)
        {
            if (!race.IsPaused)
                return false;
            // Setters persist via PlayerPrefs.Save, so only write on a
            // real change, not every stationary-touch frame.
            if (TrySliderValue(masterTrack, screenPoint, out var master))
            {
                if (Mathf.Abs(master - AudioSettings.MasterVolumeSetting) > .001f)
                    AudioSettings.SetMasterVolume(master);
                return true;
            }
            if (TrySliderValue(musicTrack, screenPoint, out var music))
            {
                if (Mathf.Abs(music - AudioSettings.MusicVolumeSetting) > .001f)
                    AudioSettings.SetMusicVolume(music);
                return true;
            }
            if (TrySliderValue(sfxTrack, screenPoint, out var sfx))
            {
                if (Mathf.Abs(sfx - AudioSettings.SfxVolumeSetting) > .001f)
                    AudioSettings.SetSfxVolume(sfx);
                return true;
            }
            if (TrySliderValue(hapticsTrack, screenPoint, out var haptics))
            {
                if (Mathf.Abs(haptics - HapticsSettings.Intensity) > .001f)
                {
                    HapticsSettings.SetIntensity(haptics);
                    // Dragging intensity up from off means "I want it".
                    if (haptics > 0.01f && !HapticsSettings.Enabled)
                        HapticsSettings.SetEnabled(true);
                }
                return true;
            }
            return false;
        }

        private static bool TrySliderValue(
            RectTransform track, Vector2 screenPoint, out float value)
        {
            value = 0f;
            if (!Contains(track, screenPoint))
                return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    track, screenPoint, null, out var local))
                return false;
            value = Mathf.Clamp01((local.x + SliderTrackWidth * .5f) / SliderTrackWidth);
            return true;
        }

        private void RefreshPresentation()
        {
            var mode = RaceUiPresentationPolicy.Resolve(race.Phase, race.IsPaused);
            var showingResults = mode == RaceOverlayMode.Results;
            pauseButtonRect.gameObject.SetActive(RaceUiPresentationPolicy.CanPause(race.Phase, race.IsPaused));
            pausePanel.SetActive(mode == RaceOverlayMode.Pause);
            resultsPanel.SetActive(showingResults);

            // Static labels only change with the locale; rewriting them
            // every frame dirties the canvas for nothing.
            if (!labelsInitialized || lastLabelLocale != RuntimeLocalization.Locale)
            {
                labelsInitialized = true;
                lastLabelLocale = RuntimeLocalization.Locale;
                // Pause button is an icon (two bars); the pause panel
                // title below carries the localised word.
                pauseTitle.text = RuntimeLocalization.Text("pause");
                resumeLabel.text = RuntimeLocalization.Text("resume");
                resultsTitle.text = RuntimeLocalization.Text("results");
                restartLabel.text = RuntimeLocalization.Text("restart");
                pauseStagesLabel.text = RuntimeLocalization.Text("stages");
                pauseRestartLabel.text = RuntimeLocalization.Text("restart");
                resultsStagesLabel.text = RuntimeLocalization.Text("stages");
                masterLabel.text = RuntimeLocalization.Text("master");
                musicLabel.text = RuntimeLocalization.Text("music");
                sfxLabel.text = RuntimeLocalization.Text("sfx");
                hapticsLabel.text = RuntimeLocalization.Text("haptics");
            }

            if (mode == RaceOverlayMode.Pause)
            {
                masterFill.sizeDelta = new Vector2(
                    SliderTrackWidth * AudioSettings.MasterVolumeSetting, 28f);
                musicFill.sizeDelta = new Vector2(
                    SliderTrackWidth * AudioSettings.MusicVolumeSetting, 28f);
                sfxFill.sizeDelta = new Vector2(
                    SliderTrackWidth * AudioSettings.SfxVolumeSetting, 28f);
                hapticsFill.sizeDelta = new Vector2(
                    SliderTrackWidth * HapticsSettings.Intensity, 28f);
                muteLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("mute")}  {OnOff(AudioSettings.Muted)}");
                vehicleLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("vehicle")}  {PlayerProfileStore.EquippedVehicleId}");
                hapticsButtonLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("haptics")}  {OnOff(HapticsSettings.Enabled)}");
                qualityLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("quality")}  {QualityText()}");
                handlingLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("handling")}  {OnOff(HandlingActivation.AuthorityEnabled)}");
                walletLabel.text = WalletText();
            }

            // Position evaluation builds an ordered race snapshot. Results are immutable once
            // displayed, so never pay ranking/string-formatting cost while the panel is hidden.
            if (!showingResults)
                return;

            // Effective settled position (medal/drift/elimination),
            // not live ranking: solo modes rank 1/1 and elimination
            // ranking still counts frozen rivals. Solo medal places
            // have no field denominator.
            var finalPosition = race.HasResultsSummary
                ? race.ResultsPosition
                : RaceHudLayoutPolicy.ClampPosition(race.Position);
            var fieldSize = race.HasResultsSummary
                ? race.ResultsFieldSize
                : race.FieldSize;
            positionLabel.text = RuntimeLocalization.Display(fieldSize > 1
                ? $"{RuntimeLocalization.LogicalText("position")}  {finalPosition}/{fieldSize}"
                : $"{RuntimeLocalization.LogicalText("position")}  {finalPosition}");
            timeLabel.text = RuntimeLocalization.Display(
                $"{RuntimeLocalization.LogicalText("time")}  {RaceHudLayoutPolicy.FormatRaceTime(race.FinishTime)}");
            var starsEarned = PlayerProfileStore.StarsForPosition(finalPosition);
            resultsStarsLabel.text = RuntimeLocalization.Display(
                $"{RuntimeLocalization.LogicalText("stars_earned")}  {starsEarned}/3" +
                (starsEarned == 0 ? $"\n{RuntimeLocalization.LogicalText("top3_hint")}" : string.Empty));
            // Earnings first (what this race paid), wallet total second.
            resultsEarnedLabel.text = race.HasResultsSummary
                ? RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("earned")}  " +
                    $"+{race.ResultsCoinsEarned} {RuntimeLocalization.LogicalText("coins")}   " +
                    $"+{race.ResultsSpiritEarned} {RuntimeLocalization.LogicalText("spirit")}")
                : string.Empty;
            resultsWalletLabel.text = RuntimeLocalization.Display(
                $"{RuntimeLocalization.LogicalText("total")}  {WalletLogical()}");
        }

        // Logical fragment: callers shape the composed line once.
        private static string OnOff(bool value) =>
            RuntimeLocalization.LogicalText(value ? "on" : "off");

        private static string QualityText()
        {
            var arabic = RuntimeLocalization.IsRtl;
            return QualitySettingsService.IsAuto
                ? QualityLabels.AutoName(arabic) + " (" +
                  QualityLabels.TierName(
                      MobileRenderQualityController.CurrentTier, arabic) + ")"
                : QualityLabels.TierName(
                      QualitySettingsService.ManualTier.Value, arabic);
        }

        // Auto -> Low -> Mid -> High -> Ultra -> Auto. Applies live via
        // QualitySettingsService (tier contract, DRS, fps target).
        private static void CycleQuality()
        {
            if (QualitySettingsService.IsAuto)
                QualitySettingsService.SetManualTier(MobileRenderTier.Low);
            else if (QualitySettingsService.ManualTier.Value < MobileRenderTier.Ultra)
                QualitySettingsService.SetManualTier(
                    QualitySettingsService.ManualTier.Value + 1);
            else
                QualitySettingsService.SetAuto();
        }

        // Handling kill-switch: persists for next spawn AND applies to
        // the live player car. Switching off seeds the legacy nitro
        // tank from the adapter so the HUD does not jump.
        private static void ToggleHandlingAuthority()
        {
            var enabled = !HandlingActivation.AuthorityEnabled;
            HandlingActivation.SetAuthorityEnabled(enabled);
            var adapter = FindFirstObjectByType<ArcadeHandlingAdapter>();
            if (adapter == null)
                return;
            adapter.PhysicsAuthority = enabled;
            if (!enabled)
                adapter.GetComponent<ArcadeCarController>()
                    ?.SyncLegacySpiritFromAdapter();
        }

        private static string WalletText() =>
            RuntimeLocalization.Display(WalletLogical());

        private static string WalletLogical() =>
            $"{RuntimeLocalization.LogicalText("coins")} {PlayerProfileStore.Profile.Coins}   " +
            $"{RuntimeLocalization.LogicalText("spirit")} {PlayerProfileStore.Profile.Spirit}   " +
            $"{RuntimeLocalization.LogicalText("stars")} {PlayerProfileStore.Career.Stars}";

        private static bool Contains(RectTransform rect, Vector2 screenPoint) =>
            rect != null && rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);

        /// <summary>Padded pause hit area: the 48x40 icon visual accepts
        /// taps across its 72x84 policy hit rect (12 left, 12 right to
        /// the safe edge, 44 down, 14 up to the safe top), tiling
        /// exactly against the PHOTO hit rect so no tap can hit both.</summary>
        private bool ContainsPause(Vector2 screenPoint)
        {
            if (pauseButtonRect == null ||
                !pauseButtonRect.gameObject.activeInHierarchy)
                return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    pauseButtonRect, screenPoint, null, out var local))
                return false;
            var rect = pauseButtonRect.rect; // pivot (1,1): x -48..0, y -40..0
            return local.x >= rect.xMin - 12f && local.x <= rect.xMax + 12f &&
                   local.y >= rect.yMin - 44f && local.y <= rect.yMax + 14f;
        }

        private void ApplySafeArea()
        {
            var safe = Screen.safeArea;
            if (safe == lastSafeArea && Screen.width == lastScreenWidth && Screen.height == lastScreenHeight) return;
            lastSafeArea = safe;
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            RaceHudLayoutPolicy.SafeAreaAnchors(safe, Screen.width, Screen.height, out var anchorMin, out var anchorMax);
            safeRoot.anchorMin = anchorMin;
            safeRoot.anchorMax = anchorMax;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        }

        private void OnDestroy()
        {
            if (race != null && race.IsPaused) race.SetPaused(false);
        }
    }
}
