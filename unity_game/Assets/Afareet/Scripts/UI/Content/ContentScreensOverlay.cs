using System;
using System.Collections.Generic;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.Rendering;
using Afareet.UI.Menu;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;
using AudioSettings = Afareet.Vehicle.AudioSettings;

namespace Afareet.UI.Content
{
    public enum ContentScreen
    {
        Settings,
        Achievements,
        Leaderboards,
        Credits
    }

    /// <summary>
    /// Settings / achievements / leaderboards / credits screens, opened
    /// from the main menu (merge point: four home buttons there).
    /// Every control binds a real store and applies immediately — no
    /// dead controls:
    ///  - graphics quality + FPS -> QualitySettingsService (live reload)
    ///  - volumes + mute -> AudioSettings (polled by presentation)
    ///  - haptics toggle/intensity -> HapticsSettings
    ///  - steering mode / sensitivities / buttons -> ControlSettings
    ///    (read by PrototypeHud)
    ///  - language -> RuntimeLocalization, reduced motion ->
    ///    CameraImpactAccessibilityPass.SetReducedMotion (the existing
    ///    camera/post/haptics key)
    ///  - replay tutorial -> TutorialStore, player name ->
    ///    LeaderboardStore (on-screen keyboard, works without a soft
    ///    keyboard plugin)
    /// Manual pointer handling like the other overlays (no EventSystem).
    /// </summary>
    public sealed class ContentScreensOverlay : MonoBehaviour
    {
        private static ContentScreensOverlay instance;

        private readonly List<(RectTransform rect, Action action)> tapTargets = new();
        private readonly List<SliderRow> sliders = new();
        private RectTransform safeRoot;
        private GameObject panel;
        private Transform contentRoot;
        private Text statusLabel;
        private ContentScreen screen = ContentScreen.Settings;
        private Action onClose;
        private string status = string.Empty;
        private SliderRow activeSlider;
        private bool editingName;
        private string nameDraft = string.Empty;
        private string boardStageId = StageRegistry.Default.Id;
        private string boardModeKey = RaceModeCatalog.SprintKey;

        private sealed class SliderRow
        {
            public RectTransform Track;
            public Image Fill;
            public Text ValueLabel;
            public Func<float> Get;
            public Action<float> Set;
            public float Min;
            public float Max;
            public Func<float, string> Format;
        }

        private static ContentScreensOverlay EnsureInstance()
        {
            if (instance != null)
                return instance;
            instance = FindFirstObjectByType<ContentScreensOverlay>();
            if (instance != null)
                return instance;
            var host = new GameObject("AFAREET CONTENT SCREENS");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<ContentScreensOverlay>();
            return instance;
        }

        public static bool IsShowing =>
            instance != null && instance.panel != null && instance.panel.activeSelf;

        public static void Show(ContentScreen target, Action closed = null)
        {
            var overlay = EnsureInstance();
            overlay.EnsureUi();
            overlay.screen = target;
            overlay.onClose = closed;
            overlay.status = string.Empty;
            overlay.editingName = false;
            overlay.panel.SetActive(true);
            overlay.Refresh();
        }

        public static void Hide()
        {
            if (instance != null && instance.panel != null)
                instance.panel.SetActive(false);
        }

        private void Awake()
        {
            if (instance == null)
                instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        private void Update()
        {
            if (panel == null || !panel.activeSelf)
                return;
            if (UnitySplashOverlay.IsShowing)
                return;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                    HandlePointDown(touch.position);
                else if (touch.phase == TouchPhase.Moved ||
                         touch.phase == TouchPhase.Stationary)
                    HandleDrag(touch.position);
                else
                    activeSlider = null;
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0))
                HandlePointDown(Input.mousePosition);
            else if (Input.GetMouseButton(0))
                HandleDrag(Input.mousePosition);
            else
                activeSlider = null;
#endif
        }

        private void HandlePointDown(Vector2 point)
        {
            for (var i = 0; i < tapTargets.Count; i++)
            {
                if (!MenuUiKit.Contains(tapTargets[i].rect, point))
                    continue;
                AudioSettings.RequestUiClick();
                tapTargets[i].action();
                return;
            }
            for (var i = 0; i < sliders.Count; i++)
            {
                if (!MenuUiKit.Contains(sliders[i].Track, point))
                    continue;
                activeSlider = sliders[i];
                ApplySliderPoint(point);
                return;
            }
        }

        private void HandleDrag(Vector2 point)
        {
            if (activeSlider != null)
                ApplySliderPoint(point);
        }

        private void ApplySliderPoint(Vector2 screenPoint)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    activeSlider.Track, screenPoint, null, out var local))
                return;
            var width = activeSlider.Track.rect.width;
            var t = Mathf.Clamp01((local.x + width * .5f) / width);
            // RTL: the fill grows from the right, so mirror the value.
            if (RuntimeLocalization.IsRtl)
                t = 1f - t;
            activeSlider.Set(Mathf.Lerp(activeSlider.Min, activeSlider.Max, t));
            RefreshSlider(activeSlider);
        }

        private static void RefreshSlider(SliderRow row)
        {
            var t = Mathf.InverseLerp(row.Min, row.Max, row.Get());
            var width = row.Track.rect.width;
            row.Fill.rectTransform.sizeDelta = new Vector2(width * t, 14f);
            var rtl = RuntimeLocalization.IsRtl;
            row.Fill.rectTransform.anchoredPosition = new Vector2(
                (rtl ? 1f : -1f) * (width - width * t) * .5f, 0f);
            row.ValueLabel.text = row.Format(row.Get());
        }

        // ---- Layout -------------------------------------------------------

        private void EnsureUi()
        {
            if (safeRoot != null)
                return;
            safeRoot = MenuUiKit.CreateCanvasRoot(transform, "Content Canvas", 120);
            panel = MenuUiKit.CreatePanel(safeRoot, "Content Panel", MenuUiKit.PanelColor);
            var root = panel.GetComponent<RectTransform>();
            MenuUiKit.CreateImage(root, "Gold Rule", new Vector2(0f, 238f),
                new Vector2(760f, 4f), MenuUiKit.AccentGold);
            contentRoot = new GameObject("Content", typeof(RectTransform)).transform;
            contentRoot.SetParent(root, false);
            var contentRect = (RectTransform)contentRoot;
            contentRect.anchorMin = contentRect.anchorMax = new Vector2(.5f, .5f);
            contentRect.sizeDelta = new Vector2(1280f, 720f);
            statusLabel = MenuUiKit.CreateText(root, "Status",
                new Vector2(0f, -322f), new Vector2(1100f, 40f), 21, FontStyle.Bold);
            statusLabel.color = MenuUiKit.AccentGold;
            panel.SetActive(false);
        }

        private void Refresh()
        {
            tapTargets.Clear();
            sliders.Clear();
            activeSlider = null;
            for (var i = contentRoot.childCount - 1; i >= 0; i--)
                Destroy(contentRoot.GetChild(i).gameObject);
            statusLabel.text = status;

            BuildHeader();
            if (editingName)
            {
                BuildNameEditor();
                return;
            }
            switch (screen)
            {
                case ContentScreen.Achievements: BuildAchievements(); break;
                case ContentScreen.Leaderboards: BuildLeaderboards(); break;
                case ContentScreen.Credits: BuildCredits(); break;
                default: BuildSettings(); break;
            }
        }

        private void BuildHeader()
        {
            var title = MenuUiKit.CreateText(contentRoot, "Title",
                new Vector2(0f, 292f), new Vector2(900f, 72f), 46, FontStyle.Bold);
            title.text = ContentLocalization.Text(
                editingName ? "player_name" : (screen switch
                {
                    ContentScreen.Achievements => "achievements",
                    ContentScreen.Leaderboards => "leaderboards",
                    ContentScreen.Credits => "credits",
                    _ => "settings"
                }));
            var subtitle = MenuUiKit.CreateText(contentRoot, "Subtitle",
                new Vector2(0f, 252f), new Vector2(900f, 34f), 19, FontStyle.Bold);
            subtitle.text = MenuUiKit.L("عفاريت الأسفلت", "3FAREET");
            subtitle.color = MenuUiKit.AccentCyan;

            AddButton(new Vector2(-548f, 292f), new Vector2(132f, 56f),
                MenuUiKit.ButtonAltColor, 20,
                ContentLocalization.Text("back"), () =>
                {
                    if (editingName)
                    {
                        editingName = false;
                        Refresh();
                        return;
                    }
                    Hide();
                    var closed = onClose;
                    onClose = null;
                    closed?.Invoke();
                });
        }

        // ---- Settings -----------------------------------------------------

        private void BuildSettings()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var leftX = rtl ? 320f : -320f;
            var rightX = -leftX;
            var y = 196f;
            const float step = 54f;

            // Left column: graphics + audio.
            AddCycleRow(leftX, y, "graphics_quality", QualityLabel(), CycleQuality);
            AddCycleRow(leftX, y -= step, "fps_target", FpsLabel(), CycleFps);
            AddSliderRow(leftX, y -= step, "audio_master",
                () => AudioSettings.MasterVolumeSetting,
                AudioSettings.SetMasterVolume, 0f, 1f, Percent);
            AddSliderRow(leftX, y -= step, "audio_music",
                () => AudioSettings.MusicVolumeSetting,
                AudioSettings.SetMusicVolume, 0f, 1f, Percent);
            AddSliderRow(leftX, y -= step, "audio_sfx",
                () => AudioSettings.SfxVolumeSetting,
                AudioSettings.SetSfxVolume, 0f, 1f, Percent);
            AddSliderRow(leftX, y -= step, "audio_ambience",
                () => AudioSettings.AmbienceVolumeSetting,
                AudioSettings.SetAmbienceVolume, 0f, 1f, Percent);
            AddToggleRow(leftX, y - step, "audio_mute",
                AudioSettings.Muted,
                () => { AudioSettings.SetMuted(!AudioSettings.Muted); Refresh(); });

            // Right column: haptics, controls, language, accessibility.
            y = 196f;
            AddToggleRow(rightX, y, "haptics", HapticsSettings.Enabled,
                () => { HapticsSettings.SetEnabled(!HapticsSettings.Enabled); Refresh(); });
            AddSliderRow(rightX, y -= step, "haptics_intensity",
                () => HapticsSettings.Intensity,
                HapticsSettings.SetIntensity, 0f, 1f, Percent);
            AddCycleRow(rightX, y -= step, "controls_mode",
                ContentLocalization.Text(ControlSettings.Mode switch
                {
                    SteeringMode.TouchOnly => "controls_touch",
                    SteeringMode.TiltOnly => "controls_tilt",
                    _ => "controls_hybrid"
                }),
                () =>
                {
                    var next = (SteeringMode)(((int)ControlSettings.Mode + 1) % 3);
                    ControlSettings.SetMode(next);
                    status = next == SteeringMode.TiltOnly
                        ? ContentLocalization.Text("controls_tilt_warning")
                        : string.Empty;
                    Refresh();
                });
            AddSliderRow(rightX, y -= step, "touch_sensitivity",
                () => ControlSettings.TouchSensitivity,
                ControlSettings.SetTouchSensitivity,
                ControlSettings.MinSensitivity, ControlSettings.MaxSensitivity,
                Multiplier);
            AddSliderRow(rightX, y -= step, "tilt_sensitivity",
                () => ControlSettings.TiltSensitivity,
                ControlSettings.SetTiltSensitivity,
                ControlSettings.MinSensitivity, ControlSettings.MaxSensitivity,
                Multiplier);
            AddToggleRow(rightX, y -= step, "steering_buttons",
                ControlSettings.SteeringButtons,
                () =>
                {
                    ControlSettings.SetSteeringButtons(
                        !ControlSettings.SteeringButtons);
                    Refresh();
                });
            AddCycleRow(rightX, y -= step, "language",
                rtl ? RuntimeLocalization.Display("العربية") : "ENGLISH",
                () =>
                {
                    RuntimeLocalization.SetLocale(rtl
                        ? AfareetLocale.English
                        : AfareetLocale.Arabic);
                    Refresh();
                });
            AddToggleRow(rightX, y - step, "reduced_motion",
                HapticsSettings.ReducedMotion,
                () =>
                {
                    CameraImpactAccessibilityPass.SetReducedMotion(
                        !HapticsSettings.ReducedMotion);
                    Refresh();
                });

            // Bottom row: name + tutorial replay.
            AddWideButton(new Vector2(leftX, -252f),
                RuntimeLocalization.Display(
                    ContentLocalization.LogicalText("player_name") + ": " +
                    LeaderboardStore.PlayerName),
                ContentLocalization.Text("tap_to_edit"), StartNameEdit);
            AddWideButton(new Vector2(rightX, -252f),
                ContentLocalization.Text("replay_tutorial"),
                TutorialStore.ReplayRequested
                    ? ContentLocalization.Text("replay_tutorial_hint")
                    : string.Empty,
                () =>
                {
                    TutorialStore.RequestReplay();
                    status = ContentLocalization.Text("replay_tutorial_hint");
                    Refresh();
                });
        }

        private string QualityLabel()
        {
            if (QualitySettingsService.IsAuto)
                // Show what Auto actually picked, e.g. "AUTO (MEDIUM)",
                // instead of a bare AUTO the player cannot judge.
                // Compose logical, shape whole line once (worker3 boundary).
                return RuntimeLocalization.Display(
                    ContentLocalization.LogicalText("auto") + " (" +
                    ContentLocalization.LogicalText(
                        QualityTierKey(MobileRenderQualityController.AutoCeilingTier)) +
                    ")");
            return ContentLocalization.Text(
                QualityTierKey(QualitySettingsService.ManualTier.Value));
        }

        private static string QualityTierKey(MobileRenderTier tier) =>
            tier switch
            {
                MobileRenderTier.Low => "quality_low",
                MobileRenderTier.Mid => "quality_mid",
                MobileRenderTier.Ultra => "quality_ultra",
                _ => "quality_high"
            };

        private void CycleQuality()
        {
            if (QualitySettingsService.IsAuto)
                QualitySettingsService.SetManualTier(MobileRenderTier.Low);
            else
            {
                switch (QualitySettingsService.ManualTier)
                {
                    case MobileRenderTier.Low:
                        QualitySettingsService.SetManualTier(MobileRenderTier.Mid);
                        break;
                    case MobileRenderTier.Mid:
                        QualitySettingsService.SetManualTier(MobileRenderTier.High);
                        break;
                    case MobileRenderTier.High:
                        QualitySettingsService.SetManualTier(MobileRenderTier.Ultra);
                        break;
                    default:
                        QualitySettingsService.SetAuto();
                        break;
                }
            }
            status = QualitySettingsService.IsAuto
                ? RuntimeLocalization.Display(
                      QualityLabels.DetectedDeviceSummary(
                          MobileRenderQualityController.DetectedDevice,
                          MobileRenderQualityController.AutoCeilingTier,
                          RuntimeLocalization.IsRtl)
                      + " · " +
                      ContentLocalization.LogicalText("quality_auto_desc"))
                : ContentLocalization.Text(
                      "quality_desc_" + QualitySettingsService.ManualTier.Value
                          .ToString().ToLowerInvariant());
            Refresh();
        }

        private string FpsLabel() =>
            QualitySettingsService.FpsTargetOverride == 0
                ? ContentLocalization.Text("fps_default")
                : QualitySettingsService.FpsTargetOverride.ToString();

        private void CycleFps()
        {
            var next = QualitySettingsService.FpsTargetOverride switch
            {
                0 => 30,
                30 => 60,
                _ => 0
            };
            QualitySettingsService.SetFpsTarget(next);
            Refresh();
        }

        private static string Percent(float value) =>
            Mathf.RoundToInt(value * 100f) + "%";

        private static string Multiplier(float value) => "x" + value.ToString("F1");

        // ---- Achievements -------------------------------------------------

        private void BuildAchievements()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var stats = AchievementStore.Stats;
            var summary = MenuUiKit.CreateText(contentRoot, "Summary",
                new Vector2(0f, 206f), new Vector2(900f, 36f), 21, FontStyle.Bold);
            summary.text = AchievementStore.UnlockedCount + " / " +
                           AchievementCatalog.All.Count;
            summary.color = MenuUiKit.AccentGold;

            for (var i = 0; i < AchievementCatalog.All.Count; i++)
            {
                var definition = AchievementCatalog.All[i];
                var column = i % 2;
                var row = i / 2;
                var slot = rtl ? 1 - column : column;
                var x = slot == 0 ? -320f : 320f;
                var y = 152f - row * 62f;
                var unlocked = AchievementStore.IsUnlocked(definition.Id);
                var card = MenuUiKit.CreateImage(contentRoot, "Ach " + definition.Id,
                    new Vector2(x, y), new Vector2(600f, 54f),
                    unlocked
                        ? new Color(.16f, .12f, .03f, .98f)
                        : MenuUiKit.CardColor);
                var name = MenuUiKit.CreateText(card.transform, "Name",
                    new Vector2(rtl ? 150f : -150f, 12f),
                    new Vector2(280f, 28f), 19, FontStyle.Bold);
                name.text = RuntimeLocalization.Display(
                    (unlocked ? "★ " : string.Empty) +
                    ContentLocalization.LogicalText(definition.NameKey));
                name.color = unlocked ? MenuUiKit.AccentGold : Color.white;
                var desc = MenuUiKit.CreateText(card.transform, "Desc",
                    new Vector2(rtl ? 150f : -150f, -14f),
                    new Vector2(280f, 24f), 14, FontStyle.Normal);
                desc.text = ContentLocalization.Text(definition.DescriptionKey);
                desc.color = MenuUiKit.TextDim;
                var progress = MenuUiKit.CreateText(card.transform, "Progress",
                    new Vector2(rtl ? -215f : 215f, 0f),
                    new Vector2(150f, 36f), 17, FontStyle.Bold);
                var current = Mathf.Min(
                    definition.Progress(stats), definition.Target);
                progress.text = unlocked
                    ? RuntimeLocalization.Display(
                        ContentLocalization.LogicalText("achievements") + " ★")
                    : FormatProgress(current) + " / " +
                      FormatProgress(definition.Target);
                progress.color = unlocked
                    ? MenuUiKit.AccentGold
                    : MenuUiKit.TextDim;
            }
        }

        private static string FormatProgress(float value) =>
            value >= 1000f
                ? Mathf.RoundToInt(value).ToString("N0")
                : Mathf.RoundToInt(value).ToString();

        // ---- Leaderboards -------------------------------------------------

        private void BuildLeaderboards()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var stage = StageRegistry.FindOrDefault(boardStageId);
            var mode = RaceModeCatalog.FindOrDefault(boardModeKey);
            var leftX = rtl ? 320f : -320f;

            AddWideButton(new Vector2(leftX, 196f),
                RuntimeLocalization.Display(stage.DisplayName(rtl)),
                string.Empty, () =>
                {
                    var index = StageRegistry.IndexOf(boardStageId);
                    boardStageId = StageRegistry.All[
                        (index + 1) % StageRegistry.All.Count].Id;
                    Refresh();
                });
            AddWideButton(new Vector2(-leftX, 196f),
                RuntimeLocalization.Display(mode.DisplayName(rtl)),
                string.Empty, () =>
                {
                    var modes = RaceModeCatalog.All;
                    var index = 0;
                    for (var i = 0; i < modes.Count; i++)
                        if (modes[i].Key == boardModeKey)
                            index = i;
                    boardModeKey = modes[(index + 1) % modes.Count].Key;
                    Refresh();
                });

            var board = LeaderboardStore.Board(boardStageId, boardModeKey);
            var higher = LeaderboardPolicy.HigherIsBetter(boardModeKey);
            if (board.Count == 0)
            {
                var empty = MenuUiKit.CreateText(contentRoot, "Empty",
                    new Vector2(0f, 40f), new Vector2(900f, 48f), 24,
                    FontStyle.Bold);
                empty.text = ContentLocalization.Text("leaderboard_empty");
                empty.color = MenuUiKit.TextDim;
            }
            for (var i = 0; i < board.Count; i++)
            {
                var entry = board[i];
                var y = 124f - i * 36f;
                var row = MenuUiKit.CreateImage(contentRoot, "Board Row",
                    new Vector2(0f, y), new Vector2(880f, 34f),
                    i == 0
                        ? new Color(.16f, .12f, .03f, .98f)
                        : MenuUiKit.CardColor);
                var rank = MenuUiKit.CreateText(row.transform, "Rank",
                    new Vector2(rtl ? 380f : -380f, 0f),
                    new Vector2(90f, 30f), 20, FontStyle.Bold);
                rank.text = "#" + (i + 1);
                rank.color = i == 0 ? MenuUiKit.AccentGold : MenuUiKit.TextDim;
                var name = MenuUiKit.CreateText(row.transform, "Name",
                    new Vector2(0f, 0f), new Vector2(520f, 30f), 20,
                    FontStyle.Bold);
                name.text = RuntimeLocalization.Display(entry.Name);
                var value = MenuUiKit.CreateText(row.transform, "Value",
                    new Vector2(rtl ? -330f : 330f, 0f),
                    new Vector2(190f, 30f), 20, FontStyle.Bold);
                value.text = LeaderboardPolicy.FormatValue(entry.Value, higher);
                value.color = MenuUiKit.TextGood;
            }

            AddWideButton(new Vector2(0f, -252f),
                RuntimeLocalization.Display(
                    ContentLocalization.LogicalText("player_name") + ": " +
                    LeaderboardStore.PlayerName),
                ContentLocalization.Text("tap_to_edit"), StartNameEdit);
        }

        // ---- Credits ------------------------------------------------------

        private void BuildCredits()
        {
            var body = MenuUiKit.CreateText(contentRoot, "Credits Body",
                new Vector2(0f, -10f), new Vector2(900f, 440f), 25,
                FontStyle.Normal);
            body.text = ContentLocalization.Text("credits_body");
            body.color = MenuUiKit.TextDim;
        }

        // ---- Name editor --------------------------------------------------

        private void StartNameEdit()
        {
            nameDraft = LeaderboardStore.PlayerName ==
                        LeaderboardPolicy.DefaultName
                ? string.Empty
                : LeaderboardStore.PlayerName;
            editingName = true;
            status = string.Empty;
            Refresh();
        }

        private void BuildNameEditor()
        {
            var display = MenuUiKit.CreateText(contentRoot, "Name Draft",
                new Vector2(0f, 196f), new Vector2(760f, 64f), 40, FontStyle.Bold);
            display.text = nameDraft.Length == 0
                ? "—" : RuntimeLocalization.Display(nameDraft);
            display.color = MenuUiKit.AccentGold;

            const string keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            const int columns = 10;
            for (var i = 0; i < keys.Length; i++)
            {
                var column = i % columns;
                var row = i / columns;
                var x = -450f + column * 100f;
                var y = 112f - row * 76f;
                var captured = keys[i];
                AddButton(new Vector2(x, y), new Vector2(88f, 64f),
                    MenuUiKit.ButtonAltColor, 26, captured.ToString(), () =>
                    {
                        if (nameDraft.Length < LeaderboardPolicy.MaxNameLength)
                            nameDraft += captured;
                        Refresh();
                    });
            }

            AddButton(new Vector2(-330f, -196f), new Vector2(200f, 64f),
                MenuUiKit.ButtonAltColor, 20,
                ContentLocalization.Text("clear"), () =>
                {
                    nameDraft = string.Empty;
                    Refresh();
                });
            AddButton(new Vector2(-110f, -196f), new Vector2(200f, 64f),
                MenuUiKit.ButtonAltColor, 24, "⌫", () =>
                {
                    if (nameDraft.Length > 0)
                        nameDraft = nameDraft.Substring(0, nameDraft.Length - 1);
                    Refresh();
                });
            AddButton(new Vector2(110f, -196f), new Vector2(200f, 64f),
                MenuUiKit.ButtonAltColor, 20, "SPACE", () =>
                {
                    if (nameDraft.Length > 0 &&
                        nameDraft.Length < LeaderboardPolicy.MaxNameLength)
                        nameDraft += " ";
                    Refresh();
                });
            AddButton(new Vector2(330f, -196f), new Vector2(200f, 64f),
                MenuUiKit.ButtonColor, 22,
                ContentLocalization.Text("done"), () =>
                {
                    LeaderboardStore.SetPlayerName(nameDraft);
                    editingName = false;
                    Refresh();
                });
        }

        // ---- Row builders -------------------------------------------------

        private void AddRowLabel(float x, float y, string key)
        {
            var rtl = RuntimeLocalization.IsRtl;
            var label = MenuUiKit.CreateText(contentRoot, "Label " + key,
                new Vector2(x + (rtl ? 150f : -150f), y),
                new Vector2(280f, 40f), 19, FontStyle.Bold);
            label.text = ContentLocalization.Text(key);
            label.alignment = rtl ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        }

        private void AddCycleRow(float x, float y, string key, string value, Action cycle)
        {
            var rtl = RuntimeLocalization.IsRtl;
            AddRowLabel(x, y, key);
            AddButton(new Vector2(x + (rtl ? -170f : 170f), y),
                new Vector2(240f, 46f), MenuUiKit.ButtonAltColor, 19, value, cycle);
        }

        private void AddToggleRow(float x, float y, string key, bool value, Action toggle)
        {
            AddCycleRow(x, y, key,
                ContentLocalization.Text(value ? "on" : "off"), toggle);
        }

        private void AddSliderRow(
            float x, float y, string key,
            Func<float> get, Action<float> set,
            float min, float max, Func<float, string> format)
        {
            var rtl = RuntimeLocalization.IsRtl;
            AddRowLabel(x, y, key);
            var trackCenter = new Vector2(x + (rtl ? -150f : 130f), y);
            var track = MenuUiKit.CreateImage(contentRoot, "Slider " + key,
                trackCenter, new Vector2(220f, 22f),
                new Color(.16f, .12f, .30f, .98f));
            var fill = MenuUiKit.CreateImage(track.transform, "Fill",
                Vector2.zero, new Vector2(0f, 14f), MenuUiKit.AccentGold);
            var valueLabel = MenuUiKit.CreateText(contentRoot, "Value " + key,
                new Vector2(x + (rtl ? -285f : 285f), y),
                new Vector2(70f, 36f), 17, FontStyle.Bold);
            var row = new SliderRow
            {
                Track = track.rectTransform,
                Fill = fill,
                ValueLabel = valueLabel,
                Get = get,
                Set = set,
                Min = min,
                Max = max,
                Format = format
            };
            sliders.Add(row);
            RefreshSlider(row);
        }

        private void AddWideButton(
            Vector2 position, string title, string detail, Action action)
        {
            var button = MenuUiKit.CreateButton(contentRoot, title, position,
                new Vector2(580f, 72f), MenuUiKit.ButtonAltColor, 24,
                out var label);
            label.text = title;
            if (!string.IsNullOrEmpty(detail))
            {
                label.rectTransform.anchoredPosition = new Vector2(0f, 14f);
                var detailLabel = MenuUiKit.CreateText(button, "Detail",
                    new Vector2(0f, -20f), new Vector2(540f, 28f), 15,
                    FontStyle.Bold);
                detailLabel.text = detail;
                detailLabel.color = MenuUiKit.TextDim;
            }
            tapTargets.Add((button, action));
        }

        private void AddButton(
            Vector2 position, Vector2 size, Color color, int fontSize,
            string text, Action action)
        {
            var button = MenuUiKit.CreateButton(contentRoot, text, position,
                size, color, fontSize, out var label);
            label.text = text;
            tapTargets.Add((button, action));
        }
    }
}
