using System;
using System.Collections.Generic;
using Afareet.CareerRuntime;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.UI.Content;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using SoundBank = Afareet.Vehicle.SoundBank;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Original Afareet main menu: night-violet/gold identity, Arabic +
    /// English, manual pointer handling like the other overlays.
    /// Screens: Home (race / modes / cups / garage / paint / daily),
    /// Modes (5 mode cards), Cups (3 championships), Garage (4 upgrade
    /// tracks), Paint shop (8 colours). Stage choice itself stays with
    /// StageSelectOverlay; this menu sets the mode/context, then either
    /// opens stage select (free race) or fires RaceRequested directly
    /// (cup race / daily event, which may use a not-yet-unlocked stage
    /// without unlocking it).
    /// </summary>
    public sealed class MainMenuOverlay : MonoBehaviour
    {
        /// <summary>Start a race on this stage with the store's selected
        /// mode / armed cup / daily context. Bootstrap subscribes.</summary>
        public static event Action<string> RaceRequested;

        private enum Screen { Home, Modes, Cups, Garage, Paint }

        private static MainMenuOverlay instance;

        private readonly List<(RectTransform rect, Action action)> tapTargets = new();
        private RectTransform safeRoot;
        private GameObject panel;
        private Transform contentRoot;
        private Text statusLabel;
        private Screen screen = Screen.Home;
        private string status = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => EnsureInstance();

        private static MainMenuOverlay EnsureInstance()
        {
            if (instance != null)
                return instance;
            instance = FindFirstObjectByType<MainMenuOverlay>();
            if (instance != null)
                return instance;
            var host = new GameObject("AFAREET MAIN MENU");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<MainMenuOverlay>();
            return instance;
        }

        public static bool IsShowing =>
            instance != null && instance.panel != null && instance.panel.activeSelf;

        public static void Show()
        {
            var overlay = EnsureInstance();
            overlay.EnsureUi();
            overlay.screen = Screen.Home;
            overlay.status = string.Empty;
            overlay.panel.SetActive(true);
            AudioSettings.SetMusicContext(AudioSettings.MusicContextMenu);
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
            // Splash input gate (activation): no menu taps under splash.
            if (UnitySplashOverlay.IsShowing)
                return;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                    HandlePoint(touch.position);
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0))
                HandlePoint(Input.mousePosition);
            else
                UpdateHover(Input.mousePosition);
#endif
        }

        private int hoveredTarget = -1;

        private void UpdateHover(Vector2 point)
        {
            var hovered = -1;
            for (var i = 0; i < tapTargets.Count; i++)
                if (MenuUiKit.Contains(tapTargets[i].rect, point))
                {
                    hovered = i;
                    break;
                }
            if (hovered >= 0 && hovered != hoveredTarget)
                AudioSettings.RequestUiSound(SoundBank.Id.UiHover);
            hoveredTarget = hovered;
        }

        private void HandlePoint(Vector2 point)
        {
            for (var i = 0; i < tapTargets.Count; i++)
            {
                if (!MenuUiKit.Contains(tapTargets[i].rect, point))
                    continue;
                AudioSettings.RequestUiClick();
                tapTargets[i].action();
                return;
            }
        }

        // ---- Layout -------------------------------------------------------

        private void EnsureUi()
        {
            if (safeRoot != null)
                return;
            safeRoot = MenuUiKit.CreateCanvasRoot(transform, "Main Menu Canvas", 100);
            panel = MenuUiKit.CreatePanel(safeRoot, "Main Menu Panel", MenuUiKit.PanelColor);
            var root = panel.GetComponent<RectTransform>();
            // Decorative skyline silhouette strip + gold rule (original art
            // made of plain shapes; no external assets).
            for (var i = 0; i < 18; i++)
            {
                var height = 60f + (i * 37 % 90);
                MenuUiKit.CreateImage(root, "Skyline",
                    new Vector2(-600f + i * 70f, -360f + height * .5f),
                    new Vector2(56f, height), new Color(.05f, .03f, .12f, .9f));
            }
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
            for (var i = contentRoot.childCount - 1; i >= 0; i--)
                Destroy(contentRoot.GetChild(i).gameObject);
            statusLabel.text = status;

            BuildHeader();
            switch (screen)
            {
                case Screen.Modes: BuildModes(); break;
                case Screen.Cups: BuildCups(); break;
                case Screen.Garage: BuildGarage(); break;
                case Screen.Paint: BuildPaint(); break;
                default: BuildHome(); break;
            }
        }

        private void BuildHeader()
        {
            var title = MenuUiKit.CreateText(contentRoot, "Title",
                new Vector2(0f, 292f), new Vector2(900f, 72f), 54, FontStyle.Bold);
            title.text = MenuUiKit.L("عفاريت الأسفلت", "3FAREET");
            title.color = Color.white;
            var subtitle = MenuUiKit.CreateText(contentRoot, "Subtitle",
                new Vector2(0f, 252f), new Vector2(900f, 34f), 19, FontStyle.Bold);
            subtitle.text = MenuUiKit.L(
                "سباقات ليلية في شوارع مصر", "NIGHT RACING ON EGYPT'S STREETS");
            subtitle.color = MenuUiKit.AccentCyan;
            var wallet = MenuUiKit.CreateText(contentRoot, "Wallet",
                new Vector2(0f, 214f), new Vector2(1100f, 36f), 21, FontStyle.Bold);
            // One logical line shaped once, so the Arabic wallet reads
            // right-to-left with each amount beside its label.
            wallet.text = MenuUiKit.L(
                $"عملات {PlayerProfileStore.Profile.Coins}   " +
                $"روح {PlayerProfileStore.Profile.Spirit}   " +
                $"نجوم {StageCareerStore.TotalStarsForUnlock}   " +
                $"كؤوس {CareerModesStore.CupTrophies}   " +
                $"انتصارات {CareerModesStore.TotalModeWins}",
                $"COINS {PlayerProfileStore.Profile.Coins}   " +
                $"SPIRIT {PlayerProfileStore.Profile.Spirit}   " +
                $"STARS {StageCareerStore.TotalStarsForUnlock}   " +
                $"TROPHIES {CareerModesStore.CupTrophies}   " +
                $"WINS {CareerModesStore.TotalModeWins}");

            AddButton(new Vector2(548f, 292f), new Vector2(132f, 56f),
                MenuUiKit.ButtonAltColor, 20,
                RuntimeLocalization.IsRtl ? "EN" : "AR", () =>
                {
                    RuntimeLocalization.SetLocale(RuntimeLocalization.IsRtl
                        ? AfareetLocale.English
                        : AfareetLocale.Arabic);
                    Refresh();
                });
            if (screen != Screen.Home)
                AddButton(new Vector2(-548f, 292f), new Vector2(132f, 56f),
                    MenuUiKit.ButtonAltColor, 20,
                    MenuUiKit.L("رجوع", "BACK"), () =>
                    {
                        AudioSettings.RequestUiSound(
                            SoundBank.Id.UiBack, replaceClick: true);
                        screen = Screen.Home;
                        status = string.Empty;
                        Refresh();
                    });
        }

        private void BuildHome()
        {
            var mode = CareerModesStore.SelectedMode;
            var rtl = RuntimeLocalization.IsRtl;
            DailyEventRules.EventForDate(DateTime.UtcNow, out var dailyStage, out var dailyMode);
            var dailyDone = CareerModesStore.DailyClaimedToday(DateTime.UtcNow);
            var cupInProgress = ChampionshipCatalog.Find(CareerModesStore.CupInProgressId);

            var left = rtl ? 300f : -300f;
            var right = -left;
            AddMenuButton(new Vector2(left, 120f),
                MenuUiKit.L("العب الآن", "RACE"),
                RuntimeLocalization.Display(
                    $"{mode.DisplayName(rtl)} — {StageCareerStore.SelectedStage.DisplayName(rtl)}"),
                MenuUiKit.ButtonColor, () =>
                {
                    AudioSettings.RequestUiSound(
                        SoundBank.Id.UiConfirm, replaceClick: true);
                    CareerModesStore.ClearArmedContext();
                    Hide();
                    StageSelectOverlay.Show(canClose: true);
                });
            AddMenuButton(new Vector2(left, 8f),
                MenuUiKit.L("أنماط السباق", "RACE MODES"),
                MenuUiKit.L("٥ أنماط × ٥ مراحل", "5 MODES x 5 STAGES"),
                MenuUiKit.ButtonAltColor, () => Go(Screen.Modes));
            AddMenuButton(new Vector2(left, -104f),
                MenuUiKit.L("بطولات الكؤوس", "CHAMPIONSHIPS"),
                cupInProgress != null
                    ? MenuUiKit.L(
                        $"كمّل {cupInProgress.DisplayName(rtl)} — سباق {CareerModesStore.CupRaceIndex + 1}",
                        $"CONTINUE {cupInProgress.DisplayName(rtl)} — RACE {CareerModesStore.CupRaceIndex + 1}")
                    : MenuUiKit.L("٣ كؤوس بجوائز كبيرة", "3 CUPS, BIG PAYOUTS"),
                MenuUiKit.ButtonAltColor, () => Go(Screen.Cups));
            AddMenuButton(new Vector2(right, 120f),
                MenuUiKit.L("الجراج", "GARAGE"),
                MenuUiKit.L("محرك • كاوتش • نيترو • شكل", "ENGINE • TIRES • NITRO • VISUAL"),
                MenuUiKit.ButtonAltColor, () => Go(Screen.Garage));
            AddMenuButton(new Vector2(right, 8f),
                MenuUiKit.L("محل الدهان", "PAINT SHOP"),
                RuntimeLocalization.Display(
                    CareerModesStore.SelectedPaint.DisplayName(rtl)),
                MenuUiKit.ButtonAltColor, () => Go(Screen.Paint));
            AddMenuButton(new Vector2(right, -104f),
                MenuUiKit.L("حدث اليوم", "DAILY EVENT"),
                dailyDone
                    ? MenuUiKit.L(
                        $"خلصته النهاردة — سلسلة {CareerModesStore.DailyStreak} يوم",
                        $"DONE TODAY — {CareerModesStore.DailyStreak} DAY STREAK")
                    : RuntimeLocalization.Display(
                        $"{dailyMode.DisplayName(rtl)} — {dailyStage.DisplayName(rtl)}  +" +
                        $"{CareerModesStore.DailyRewardPreviewCoins(DateTime.UtcNow)}"),
                dailyDone ? MenuUiKit.ButtonAltColor : new Color(.55f, .32f, .02f, .96f),
                () =>
                {
                    CareerModesStore.SelectMode(dailyMode.Key);
                    // Already claimed today: free-play the event
                    // without arming a bonus that cannot pay again.
                    if (dailyDone)
                        CareerModesStore.ClearArmedContext();
                    else
                        CareerModesStore.ArmDailyRace();
                    Hide();
                    RaceRequested?.Invoke(dailyStage.Id);
                });

            // Content slice: settings / achievements / leaderboards /
            // credits. Each hides the menu and re-shows it on close.
            var contentButtons = new[]
            {
                (ContentScreen.Settings, "settings"),
                (ContentScreen.Achievements, "achievements"),
                (ContentScreen.Leaderboards, "leaderboards"),
                (ContentScreen.Credits, "credits")
            };
            for (var i = 0; i < contentButtons.Length; i++)
            {
                var slot = rtl ? contentButtons.Length - 1 - i : i;
                var captured = contentButtons[i].Item1;
                AddButton(
                    new Vector2(-405f + slot * 270f, -216f),
                    new Vector2(252f, 64f), MenuUiKit.ButtonAltColor, 20,
                    ContentLocalization.Text(contentButtons[i].Item2), () =>
                    {
                        Hide();
                        ContentScreensOverlay.Show(captured, Show);
                    });
            }
        }

        private void BuildModes()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var modes = RaceModeCatalog.All;
            const float cardWidth = 232f;
            const float cardHeight = 330f;
            const float gap = 14f;
            var totalWidth = modes.Count * cardWidth + (modes.Count - 1) * gap;
            for (var i = 0; i < modes.Count; i++)
            {
                var mode = modes[i];
                var slot = rtl ? modes.Count - 1 - i : i;
                var x = -totalWidth * .5f + cardWidth * .5f + slot * (cardWidth + gap);
                var selected = CareerModesStore.SelectedMode.Key == mode.Key;
                var card = MenuUiKit.CreateImage(contentRoot, "Mode Card " + mode.Key,
                    new Vector2(x, -30f), new Vector2(cardWidth, cardHeight),
                    selected ? new Color(.16f, .08f, .34f, .98f) : MenuUiKit.CardColor);
                if (selected)
                    MenuUiKit.CreateImage(card.transform, "Selected",
                        new Vector2(0f, cardHeight * .5f - 5f),
                        new Vector2(cardWidth, 10f), MenuUiKit.AccentGold);
                var name = MenuUiKit.CreateText(card.transform, "Name",
                    new Vector2(0f, 128f), new Vector2(cardWidth - 16f, 44f),
                    25, FontStyle.Bold);
                name.text = RuntimeLocalization.Display(mode.DisplayName(rtl));
                name.color = MenuUiKit.AccentGold;
                var desc = MenuUiKit.CreateText(card.transform, "Desc",
                    new Vector2(0f, 52f), new Vector2(cardWidth - 24f, 96f),
                    17, FontStyle.Normal);
                desc.text = RuntimeLocalization.Display(mode.Description(rtl));
                desc.color = MenuUiKit.TextDim;
                var facts = MenuUiKit.CreateText(card.transform, "Facts",
                    new Vector2(0f, -52f), new Vector2(cardWidth - 16f, 76f),
                    17, FontStyle.Bold);
                facts.text = MenuUiKit.L(
                    $"لفات {mode.Laps}\nمنافسين {mode.RivalCount}\nمكافأة ×{mode.RewardMultiplier:F1}",
                    $"LAPS {mode.Laps}\nRIVALS {mode.RivalCount}\nREWARD x{mode.RewardMultiplier:F1}");
                var best = BestTextForMode(mode.Key);
                var bestLabel = MenuUiKit.CreateText(card.transform, "Best",
                    new Vector2(0f, -128f), new Vector2(cardWidth - 16f, 40f),
                    16, FontStyle.Bold);
                bestLabel.text = best;
                bestLabel.color = MenuUiKit.TextGood;
                var captured = mode;
                tapTargets.Add((card.rectTransform, () =>
                {
                    AudioSettings.RequestUiSound(
                        SoundBank.Id.UiConfirm, replaceClick: true);
                    CareerModesStore.SelectMode(captured.Key);
                    status = MenuUiKit.L(
                        $"اخترت {captured.DisplayName(true)} — دوس العب الآن من القائمة",
                        $"{captured.DisplayName(false)} SELECTED — TAP RACE ON THE MENU");
                    Refresh();
                }));
            }
        }

        private string BestTextForMode(string modeKey)
        {
            // Best across stages for the card footer.
            var best = -1f;
            foreach (var stage in StageRegistry.All)
            {
                var value = CareerModesStore.BestFor(stage.Id, modeKey);
                if (value < 0f)
                    continue;
                if (best < 0f || (modeKey == RaceModeCatalog.DriftKey
                        ? value > best
                        : value < best))
                    best = value;
            }
            if (best < 0f)
                return MenuUiKit.L("لسه ملعبتوش", "NOT PLAYED YET");
            return modeKey == RaceModeCatalog.DriftKey
                ? MenuUiKit.L($"أفضل نقاط {(int)best}", $"BEST {(int)best} PTS")
                : MenuUiKit.L($"أفضل وقت {best:F1} ث", $"BEST {best:F1}s");
        }

        private void BuildCups()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var cups = ChampionshipCatalog.All;
            for (var i = 0; i < cups.Count; i++)
            {
                var cup = cups[i];
                var y = 110f - i * 132f;
                var inProgress = CareerModesStore.CupInProgressId == cup.Id;
                var row = MenuUiKit.CreateImage(contentRoot, "Cup " + cup.Id,
                    new Vector2(0f, y), new Vector2(1060f, 116f),
                    inProgress ? new Color(.16f, .08f, .34f, .98f) : MenuUiKit.CardColor);
                var name = MenuUiKit.CreateText(row.transform, "Name",
                    new Vector2(rtl ? 300f : -300f, 30f), new Vector2(420f, 42f),
                    27, FontStyle.Bold);
                name.text = RuntimeLocalization.Display(
                    cup.DisplayName(rtl) +
                    (CareerModesStore.HasCompletedCup(cup.Id)
                        ? rtl ? "  ★ كسبته قبل كده" : "  ★ WON BEFORE"
                        : string.Empty));
                name.color = MenuUiKit.AccentGold;
                var races = new List<string>();
                foreach (var race in cup.Races)
                    races.Add(
                        $"{StageRegistry.FindOrDefault(race.StageId).DisplayName(rtl)} " +
                        $"({RaceModeCatalog.FindOrDefault(race.ModeKey).DisplayName(rtl)})");
                var detail = MenuUiKit.CreateText(row.transform, "Races",
                    new Vector2(rtl ? 300f : -300f, -22f), new Vector2(560f, 56f),
                    16, FontStyle.Normal);
                detail.text = RuntimeLocalization.Display(
                    string.Join("  •  ", races));
                detail.color = MenuUiKit.TextDim;
                var action = MenuUiKit.CreateText(row.transform, "Action",
                    new Vector2(rtl ? -380f : 380f, 0f), new Vector2(260f, 80f),
                    21, FontStyle.Bold);
                action.text = inProgress
                    ? MenuUiKit.L(
                        $"كمّل\nسباق {CareerModesStore.CupRaceIndex + 1}/{cup.Races.Count} • {CareerModesStore.CupPoints} نقطة",
                        $"CONTINUE\nRACE {CareerModesStore.CupRaceIndex + 1}/{cup.Races.Count} • {CareerModesStore.CupPoints} PTS")
                    : MenuUiKit.L(
                        $"ابدأ\nجائزة {cup.CompletionCoins} عملة",
                        $"START\n{cup.CompletionCoins} COIN PRIZE");
                action.color = MenuUiKit.TextGood;
                var captured = cup;
                tapTargets.Add((row.rectTransform, () =>
                {
                    AudioSettings.RequestUiSound(
                        SoundBank.Id.UiConfirm, replaceClick: true);
                    var race = CareerModesStore.CupInProgressId == captured.Id
                        ? CareerModesStore.ContinueCup()
                        : CareerModesStore.StartCup(captured.Id);
                    if (race == null)
                        return;
                    CareerModesStore.SelectMode(race.Value.ModeKey);
                    Hide();
                    RaceRequested?.Invoke(race.Value.StageId);
                }));
            }
        }

        private void BuildGarage()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var tracks = GarageCatalog.Tracks;
            for (var i = 0; i < tracks.Count; i++)
            {
                var track = tracks[i];
                var level = CareerModesStore.LevelOf(track);
                var cost = GarageCatalog.NextLevelCost(track, level);
                var y = 128f - i * 104f;
                var row = MenuUiKit.CreateImage(contentRoot, "Garage " + track,
                    new Vector2(0f, y), new Vector2(1060f, 92f), MenuUiKit.CardColor);
                var name = MenuUiKit.CreateText(row.transform, "Name",
                    new Vector2(rtl ? 360f : -360f, 18f), new Vector2(300f, 40f),
                    25, FontStyle.Bold);
                name.text = RuntimeLocalization.Display(
                    GarageCatalog.TrackName(track, rtl));
                var effect = MenuUiKit.CreateText(row.transform, "Effect",
                    new Vector2(rtl ? 360f : -360f, -22f), new Vector2(340f, 34f),
                    16, FontStyle.Normal);
                effect.text = RuntimeLocalization.Display(
                    GarageCatalog.TrackEffectSummary(track, rtl));
                effect.color = MenuUiKit.TextDim;
                MenuUiKit.CreatePips(row.transform, level, GarageCatalog.MaxLevel,
                    MenuUiKit.AccentCyan, new Vector2(0f, 0f), 34f, 18f);
                var captured = track;
                if (cost < 0)
                {
                    var maxed = MenuUiKit.CreateText(row.transform, "Maxed",
                        new Vector2(rtl ? -380f : 380f, 0f), new Vector2(240f, 56f),
                        22, FontStyle.Bold);
                    maxed.text = MenuUiKit.L("أقصى مستوى ★", "MAX LEVEL ★");
                    maxed.color = MenuUiKit.AccentGold;
                }
                else
                {
                    var button = MenuUiKit.CreateButton(row.transform, "Buy",
                        new Vector2(rtl ? -380f : 380f, 0f), new Vector2(260f, 62f),
                        PlayerProfileStore.Profile.Coins >= cost
                            ? MenuUiKit.ButtonColor
                            : MenuUiKit.CardLockedColor,
                        21, out var label);
                    label.text = MenuUiKit.L(
                        $"طوّر — {cost} عملة", $"UPGRADE — {cost}");
                    tapTargets.Add((button, () =>
                    {
                        var bought = CareerModesStore.TryBuyUpgrade(captured);
                        AudioSettings.RequestUiSound(
                            bought ? SoundBank.Id.UiPurchase
                                   : SoundBank.Id.UiError,
                            replaceClick: true);
                        status = bought
                            ? MenuUiKit.L("اتطوّر! هيبان في السباق الجاي",
                                          "UPGRADED! APPLIES NEXT RACE")
                            : MenuUiKit.L("عملات مش كفاية", "NOT ENOUGH COINS");
                        Refresh();
                    }));
                }
            }
        }

        private void BuildPaint()
        {
            var rtl = RuntimeLocalization.IsRtl;
            var paints = PaintCatalog.All;
            for (var i = 0; i < paints.Count; i++)
            {
                var paint = paints[i];
                var column = i % 4;
                var rowIndex = i / 4;
                var slot = rtl ? 3 - column : column;
                var x = -405f + slot * 270f;
                var y = 78f - rowIndex * 196f;
                var owned = CareerModesStore.OwnsPaint(paint.Id);
                var selected = CareerModesStore.SelectedPaint.Id == paint.Id;
                var card = MenuUiKit.CreateImage(contentRoot, "Paint " + paint.Id,
                    new Vector2(x, y), new Vector2(248f, 176f),
                    selected ? new Color(.16f, .08f, .34f, .98f) : MenuUiKit.CardColor);
                MenuUiKit.CreateImage(card.transform, "Swatch",
                    new Vector2(0f, 38f), new Vector2(200f, 64f),
                    new Color(paint.BodyR, paint.BodyG, paint.BodyB));
                MenuUiKit.CreateImage(card.transform, "Accent Strip",
                    new Vector2(0f, 2f), new Vector2(200f, 10f),
                    new Color(paint.AccentR, paint.AccentG, paint.AccentB));
                var name = MenuUiKit.CreateText(card.transform, "Name",
                    new Vector2(0f, -34f), new Vector2(232f, 36f), 19, FontStyle.Bold);
                name.text = RuntimeLocalization.Display(paint.DisplayName(rtl));
                var price = MenuUiKit.CreateText(card.transform, "Price",
                    new Vector2(0f, -66f), new Vector2(232f, 32f), 17, FontStyle.Bold);
                price.text = selected
                    ? MenuUiKit.L("مختار دلوقتي ★", "SELECTED ★")
                    : owned
                        ? MenuUiKit.L("عندك — دوس تختاره", "OWNED — TAP TO USE")
                        : MenuUiKit.L($"{paint.PriceCoins} عملة", $"{paint.PriceCoins} COINS");
                price.color = selected ? MenuUiKit.AccentGold : MenuUiKit.TextGood;
                var captured = paint;
                tapTargets.Add((card.rectTransform, () =>
                {
                    var wasOwned = CareerModesStore.OwnsPaint(captured.Id);
                    var applied =
                        CareerModesStore.TryBuyOrSelectPaint(captured.Id);
                    AudioSettings.RequestUiSound(
                        !applied ? SoundBank.Id.UiError
                        : wasOwned ? SoundBank.Id.UiEquip
                        : SoundBank.Id.UiPurchase,
                        replaceClick: true);
                    status = applied
                        ? MenuUiKit.L("الدهان اتغيّر — هيبان في السباق الجاي",
                                      "PAINT APPLIED NEXT RACE")
                        : MenuUiKit.L("عملات مش كفاية", "NOT ENOUGH COINS");
                    Refresh();
                }));
            }
        }

        // ---- Helpers --------------------------------------------------------

        private void Go(Screen next)
        {
            screen = next;
            AudioSettings.SetMusicContext(
                next == Screen.Garage || next == Screen.Paint
                    ? AudioSettings.MusicContextGarage
                    : AudioSettings.MusicContextMenu);
            status = string.Empty;
            Refresh();
        }

        private void AddMenuButton(
            Vector2 position, string title, string detail, Color color, Action action)
        {
            var button = MenuUiKit.CreateButton(contentRoot, title, position,
                new Vector2(540f, 96f), color, 30, out var label);
            label.text = title;
            label.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            var detailLabel = MenuUiKit.CreateText(button, "Detail",
                new Vector2(0f, -26f), new Vector2(516f, 34f), 17, FontStyle.Bold);
            detailLabel.text = detail;
            detailLabel.color = MenuUiKit.TextDim;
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
