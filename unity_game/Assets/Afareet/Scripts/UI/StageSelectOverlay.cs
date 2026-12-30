using System;
using System.Collections.Generic;
using Afareet.CareerRuntime;
using Afareet.UI.Menu;
using Afareet.Progression;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using SoundBank = Afareet.Vehicle.SoundBank;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI
{
    /// <summary>
    /// Stage-select screen + loading transition. Five cards (stage 1 Cairo
    /// night plus the four new stages) with route-preview minimap,
    /// difficulty pips, best stars earned and lock state; locked stages
    /// show their star gate / coin price and can be bought with a
    /// tap-to-arm, tap-again-to-confirm purchase. Arabic (RTL card order)
    /// and English via RuntimeLocalization, with an in-screen language
    /// toggle. Manual pointer handling like ProductionRaceFlowOverlay:
    /// the runtime has no EventSystem.
    ///
    /// Flow contract with bootstrap: Show() at boot (menu first, no track
    /// built yet) and from pause/results; StageChosen fires with the
    /// selected stage id after the selection is persisted; bootstrap then
    /// ShowLoading(definition), builds the stage, HideLoading().
    /// </summary>
    public sealed class StageSelectOverlay : MonoBehaviour
    {
        public static event Action<string> StageChosen;
        public static event Action Closed;

        private const float CardWidth = 232f;
        private const float CardHeight = 404f;
        private const float CardGap = 14f;
        private const float PreviewWidth = 196f;
        private const float PreviewHeight = 150f;

        private static StageSelectOverlay instance;

        private readonly List<RectTransform> cardRects = new();
        private readonly List<StageDefinition> cardStages = new();
        private readonly Dictionary<string, StagePreviewPoint[]> previewCache = new();

        private RectTransform safeRoot;
        private GameObject selectPanel;
        private GameObject loadingPanel;
        private Text titleLabel;
        private Text walletLabel;
        private Text statusLabel;
        private Text loadingNameLabel;
        private Text loadingLabel;
        private Text loadingTipLabel;
        private RectTransform languageButtonRect;
        private Text languageLabel;
        private RectTransform backButtonRect;
        private Text backLabel;
        private Transform cardsParent;
        private bool canClose;
        private string armedPurchaseStageId;
        private Rect lastSafeArea;
        private int lastScreenWidth;
        private int lastScreenHeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => EnsureInstance();

        private static StageSelectOverlay EnsureInstance()
        {
            if (instance != null)
                return instance;
            instance = FindFirstObjectByType<StageSelectOverlay>();
            if (instance != null)
                return instance;
            var host = new GameObject("AFAREET STAGE SELECT");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<StageSelectOverlay>();
            return instance;
        }

        public static bool IsShowing =>
            instance != null && instance.selectPanel != null &&
            instance.selectPanel.activeSelf;

        public static void Show(bool canClose)
        {
            var overlay = EnsureInstance();
            overlay.canClose = canClose;
            overlay.armedPurchaseStageId = null;
            overlay.EnsureUi();
            overlay.selectPanel.SetActive(true);
            overlay.Refresh();
        }

        public static void Hide()
        {
            if (instance != null && instance.selectPanel != null)
                instance.selectPanel.SetActive(false);
        }

        public static void ShowLoading(StageDefinition definition)
        {
            var overlay = EnsureInstance();
            overlay.EnsureUi();
            overlay.selectPanel.SetActive(false);
            overlay.loadingPanel.SetActive(true);
            overlay.loadingNameLabel.text = RuntimeLocalization.Display(
                definition.DisplayName(RuntimeLocalization.IsRtl));
            if (overlay.loadingTipLabel != null)
                overlay.loadingTipLabel.text = LoadingTips.TipForNow();
        }

        public static void HideLoading()
        {
            if (instance != null && instance.loadingPanel != null)
                instance.loadingPanel.SetActive(false);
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
            if (safeRoot == null)
                return;
            ApplySafeArea();
            if (loadingPanel != null && loadingPanel.activeSelf)
            {
                var dots = 1 + (int)(Time.unscaledTime * 2f) % 3;
                // Compose logically, shape once: the dots land on the
                // left of the Arabic word, where RTL reading ends.
                loadingLabel.text = RuntimeLocalization.Display(
                    RuntimeLocalization.LogicalText("loading") +
                    new string('.', dots));
            }
            if (selectPanel == null || !selectPanel.activeSelf)
                return;
            if (UnitySplashOverlay.IsShowing)
                return;
            HandlePointerInput();
        }

        private void EnsureUi()
        {
            if (safeRoot != null)
                return;

            var canvasObject = new GameObject(
                "Stage Select Canvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 95;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = .5f;

            safeRoot = new GameObject("Safe Area", typeof(RectTransform))
                .GetComponent<RectTransform>();
            safeRoot.SetParent(canvasObject.transform, false);
            safeRoot.anchorMin = Vector2.zero;
            safeRoot.anchorMax = Vector2.one;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;

            selectPanel = CreatePanel("Stage Select Panel", new Color(.012f, .008f, .05f, .97f));
            var selectRoot = selectPanel.GetComponent<RectTransform>();
            titleLabel = CreateText(selectRoot, "Title", new Vector2(0f, 292f),
                new Vector2(700f, 64f), 40, FontStyle.Bold);
            walletLabel = CreateText(selectRoot, "Wallet", new Vector2(0f, 244f),
                new Vector2(900f, 40f), 22, FontStyle.Bold);
            statusLabel = CreateText(selectRoot, "Status", new Vector2(0f, -292f),
                new Vector2(1000f, 44f), 22, FontStyle.Bold);
            statusLabel.color = new Color(1f, .78f, .25f);

            languageButtonRect = CreateButton(
                selectRoot, "Language Button", new Vector2(.5f, .5f),
                new Vector2(548f, 292f), new Vector2(132f, 56f), out languageLabel);
            backButtonRect = CreateButton(
                selectRoot, "Back Button", new Vector2(.5f, .5f),
                new Vector2(-548f, 292f), new Vector2(132f, 56f), out backLabel);

            cardsParent = new GameObject("Cards", typeof(RectTransform)).transform;
            cardsParent.SetParent(selectRoot, false);
            var cardsRect = (RectTransform)cardsParent;
            cardsRect.anchorMin = cardsRect.anchorMax = new Vector2(.5f, .5f);
            cardsRect.pivot = new Vector2(.5f, .5f);
            cardsRect.anchoredPosition = new Vector2(0f, -18f);
            cardsRect.sizeDelta = new Vector2(1280f, CardHeight);

            loadingPanel = CreatePanel("Loading Panel", new Color(.008f, .005f, .03f, 1f));
            var loadingRoot = loadingPanel.GetComponent<RectTransform>();
            loadingNameLabel = CreateText(loadingRoot, "Loading Stage",
                new Vector2(0f, 44f), new Vector2(1000f, 72f), 44, FontStyle.Bold);
            loadingLabel = CreateText(loadingRoot, "Loading Label",
                new Vector2(0f, -36f), new Vector2(600f, 48f), 26, FontStyle.Bold);
            loadingLabel.color = new Color(.45f, .85f, 1f);
            loadingTipLabel = CreateText(loadingRoot, "Loading Tip",
                new Vector2(0f, -120f), new Vector2(1000f, 56f), 21, FontStyle.Bold);
            loadingTipLabel.color = new Color(1f, .78f, .25f);

            selectPanel.SetActive(false);
            loadingPanel.SetActive(false);
        }

        private GameObject CreatePanel(string name, Color color)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(safeRoot, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = panel.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        private void Refresh()
        {
            var rtl = RuntimeLocalization.IsRtl;
            titleLabel.text = RuntimeLocalization.Text("select_stage");
            walletLabel.text = RuntimeLocalization.Display(
                $"{RuntimeLocalization.LogicalText("coins")} {PlayerProfileStore.Profile.Coins}   " +
                $"{RuntimeLocalization.LogicalText("stars")} {StageCareerStore.TotalStarsForUnlock}   " +
                $"{RuntimeLocalization.LogicalText("spirit")} {PlayerProfileStore.Profile.Spirit}");
            languageLabel.text = rtl ? "EN" : "AR";
            backLabel.text = RuntimeLocalization.Text("back");
            backButtonRect.gameObject.SetActive(canClose);
            statusLabel.text = string.Empty;

            for (var i = cardsParent.childCount - 1; i >= 0; i--)
                Destroy(cardsParent.GetChild(i).gameObject);
            cardRects.Clear();
            cardStages.Clear();

            var stages = StageRegistry.All;
            var totalWidth = stages.Count * CardWidth + (stages.Count - 1) * CardGap;
            for (var i = 0; i < stages.Count; i++)
            {
                // RTL: stage 1 starts from the right.
                var slot = rtl ? stages.Count - 1 - i : i;
                var x = -totalWidth * .5f + CardWidth * .5f + slot * (CardWidth + CardGap);
                BuildCard(stages[i], new Vector2(x, 0f));
            }
        }

        private void BuildCard(StageDefinition definition, Vector2 position)
        {
            var rtl = RuntimeLocalization.IsRtl;
            var unlocked = StageCareerStore.IsUnlocked(definition);
            var selected = StageCareerStore.SelectedStage.Id == definition.Id;
            var bestStars = StageCareerStore.State.BestStarsFor(definition.Id);
            var bestPosition = StageCareerStore.State.BestPositionFor(definition.Id);
            var accent = AccentFor(definition);

            var card = new GameObject(
                "Stage Card " + definition.Id, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(cardsParent, false);
            var cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = cardRect.anchorMax = new Vector2(.5f, .5f);
            cardRect.pivot = new Vector2(.5f, .5f);
            cardRect.anchoredPosition = position;
            cardRect.sizeDelta = new Vector2(CardWidth, CardHeight);
            card.GetComponent<Image>().color = unlocked
                ? new Color(.07f, .05f, .16f, .98f)
                : new Color(.04f, .035f, .07f, .98f);
            card.GetComponent<Image>().raycastTarget = false;
            cardRects.Add(cardRect);
            cardStages.Add(definition);

            if (selected)
            {
                var frame = CreateImage(cardRect, "Selected Frame",
                    Vector2.zero, new Vector2(CardWidth + 8f, CardHeight + 8f),
                    new Color(accent.r, accent.g, accent.b, .35f));
                frame.transform.SetAsFirstSibling();
            }
            CreateImage(cardRect, "Accent", new Vector2(0f, CardHeight * .5f - 5f),
                new Vector2(CardWidth, 10f), unlocked ? accent : Dim(accent));

            var stageNumber = StageRegistry.IndexOf(definition.Id) + 1;
            var numberLabel = CreateText(cardRect, "Number",
                new Vector2(0f, CardHeight * .5f - 42f),
                new Vector2(CardWidth - 16f, 36f), 20, FontStyle.Bold);
            numberLabel.text = stageNumber.ToString();
            numberLabel.color = accent;

            BuildPreview(cardRect, definition, unlocked ? accent : Dim(accent));

            var nameLabel = CreateText(cardRect, "Name",
                new Vector2(0f, -38f), new Vector2(CardWidth - 14f, 62f), 23,
                FontStyle.Bold);
            nameLabel.text = RuntimeLocalization.Display(definition.DisplayName(rtl));
            if (!unlocked)
                nameLabel.color = new Color(.72f, .72f, .8f);

            BuildPips(cardRect, definition.Difficulty, accent,
                new Vector2(0f, -84f));
            var difficultyLabel = CreateText(cardRect, "Difficulty",
                new Vector2(0f, -112f), new Vector2(CardWidth - 16f, 30f), 16,
                FontStyle.Bold);
            difficultyLabel.text = RuntimeLocalization.Display(
                $"{RuntimeLocalization.LogicalText("difficulty")} {definition.Difficulty}/5");
            difficultyLabel.color = new Color(.75f, .8f, .95f);

            BuildStars(cardRect, bestStars, new Vector2(0f, -146f));

            var footer = CreateText(cardRect, "Footer",
                new Vector2(0f, -CardHeight * .5f + 34f),
                new Vector2(CardWidth - 14f, 58f), 17, FontStyle.Bold);
            if (!unlocked)
            {
                footer.color = new Color(1f, .55f, .45f);
                footer.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("locked")}\n" +
                    $"{RuntimeLocalization.LogicalText("need_stars")} {definition.UnlockStars} " +
                    $"{RuntimeLocalization.LogicalText("or_coins")} {definition.UnlockCoins}");
            }
            else if (bestPosition > 0)
            {
                footer.color = new Color(.65f, .95f, .75f);
                footer.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("best")} #{bestPosition}  " +
                    $"{RuntimeLocalization.LogicalText("race_now")}");
            }
            else
            {
                footer.color = new Color(.65f, .95f, .75f);
                footer.text = RuntimeLocalization.Text("race_now");
            }
        }

        private void BuildPreview(
            RectTransform cardRect, StageDefinition definition, Color color)
        {
            var previewRoot = new GameObject("Preview", typeof(RectTransform), typeof(Image));
            previewRoot.transform.SetParent(cardRect, false);
            var previewRect = previewRoot.GetComponent<RectTransform>();
            previewRect.anchorMin = previewRect.anchorMax = new Vector2(.5f, .5f);
            previewRect.pivot = new Vector2(.5f, .5f);
            previewRect.anchoredPosition = new Vector2(0f, 78f);
            previewRect.sizeDelta = new Vector2(PreviewWidth, PreviewHeight);
            previewRoot.GetComponent<Image>().color = new Color(.02f, .03f, .09f, .95f);
            previewRoot.GetComponent<Image>().raycastTarget = false;

            var points = PreviewPointsFor(definition);
            if (points == null || points.Length < 2)
                return;
            for (var i = 0; i < points.Length; i++)
            {
                var a = ToPreview(points[i]);
                var b = ToPreview(points[(i + 1) % points.Length]);
                CreateSegment(previewRect, a, b, color);
            }
            // Start/finish marker.
            var start = CreateImage(previewRect, "Start", ToPreview(points[0]),
                new Vector2(11f, 11f), new Color(1f, .85f, .25f));
            start.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        private StagePreviewPoint[] PreviewPointsFor(StageDefinition definition)
        {
            if (previewCache.TryGetValue(definition.Id, out var cached))
                return cached;
            // Real builder polyline when the stage provides one; stylized
            // registry route otherwise (also before the builder exists).
            var points = StageBuilderResolver.TryGetPreviewRoute(definition);
            if (points == null)
            {
                var route = definition.PreviewRoute;
                points = new StagePreviewPoint[route.Count];
                for (var i = 0; i < route.Count; i++)
                    points[i] = route[i];
            }
            previewCache[definition.Id] = points;
            return points;
        }

        private static Vector2 ToPreview(StagePreviewPoint point) => new(
            (point.X - .5f) * PreviewWidth,
            (point.Y - .5f) * PreviewHeight);

        private static void CreateSegment(
            RectTransform parent, Vector2 a, Vector2 b, Color color)
        {
            var delta = b - a;
            var length = delta.magnitude;
            if (length < .5f)
                return;
            var segment = CreateImage(parent, "Route Segment",
                (a + b) * .5f, new Vector2(length + 3f, 4.5f), color);
            segment.rectTransform.localRotation =
                Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        private static void BuildPips(
            RectTransform cardRect, int difficulty, Color accent, Vector2 center)
        {
            for (var i = 0; i < 5; i++)
            {
                var pip = CreateImage(cardRect, "Difficulty Pip",
                    center + new Vector2((i - 2) * 22f, 0f),
                    new Vector2(13f, 13f),
                    i < difficulty ? accent : new Color(.25f, .25f, .35f));
                pip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
        }

        private static void BuildStars(
            RectTransform cardRect, int bestStars, Vector2 center)
        {
            for (var i = 0; i < 3; i++)
            {
                var star = CreateImage(cardRect, "Best Star",
                    center + new Vector2((i - 1) * 34f, 0f),
                    new Vector2(20f, 20f),
                    i < bestStars
                        ? new Color(1f, .78f, .18f)
                        : new Color(.28f, .28f, .38f));
                star.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
        }

        private void HandlePointerInput()
        {
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                    HandlePoint(touch.position);
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0))
                HandlePoint(Input.mousePosition);
#endif
        }

        private void HandlePoint(Vector2 screenPoint)
        {
            if (Contains(languageButtonRect, screenPoint))
            {
                RuntimeLocalization.SetLocale(
                    RuntimeLocalization.IsRtl
                        ? AfareetLocale.English
                        : AfareetLocale.Arabic);
                AudioSettings.RequestUiClick();
                Refresh();
                return;
            }
            if (canClose && Contains(backButtonRect, screenPoint))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiBack);
                Hide();
                Closed?.Invoke();
                return;
            }
            for (var i = 0; i < cardRects.Count; i++)
            {
                if (!Contains(cardRects[i], screenPoint))
                    continue;
                OnCardTapped(cardStages[i]);
                return;
            }
        }

        private void OnCardTapped(StageDefinition definition)
        {
            if (StageCareerStore.IsUnlocked(definition))
            {
                armedPurchaseStageId = null;
                AudioSettings.RequestUiSound(SoundBank.Id.UiConfirm);
                if (StageCareerStore.TrySelectStage(definition.Id))
                {
                    Hide();
                    StageChosen?.Invoke(definition.Id);
                }
                return;
            }

            if (!StageCareerStore.CanPurchase(definition))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiError);
                armedPurchaseStageId = null;
                statusLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("locked")}: " +
                    $"{RuntimeLocalization.LogicalText("need_stars")} " +
                    $"{StageUnlockPolicy.MissingStars(definition, StageCareerStore.TotalStarsForUnlock)} " +
                    $"{RuntimeLocalization.LogicalText("or_coins")} {definition.UnlockCoins} " +
                    $"({RuntimeLocalization.LogicalText("not_enough_coins")})");
                return;
            }

            if (armedPurchaseStageId != definition.Id)
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiConfirm);
                armedPurchaseStageId = definition.Id;
                statusLabel.text = RuntimeLocalization.Display(
                    $"{definition.DisplayName(RuntimeLocalization.IsRtl)} — " +
                    $"{definition.UnlockCoins} {RuntimeLocalization.LogicalText("coins")}. " +
                    RuntimeLocalization.LogicalText("tap_buy"));
                return;
            }

            armedPurchaseStageId = null;
            if (StageCareerStore.TryPurchaseStage(definition.Id))
            {
                AudioSettings.RequestUiSound(SoundBank.Id.UiPurchase);
                SoundBank.Play(SoundBank.Id.UnlockFanfare, .8f);
                Refresh();
                statusLabel.text = RuntimeLocalization.Display(
                    $"{RuntimeLocalization.LogicalText("unlocked")}: " +
                    definition.DisplayName(RuntimeLocalization.IsRtl));
            }
            else
                AudioSettings.RequestUiSound(SoundBank.Id.UiError);
        }

        private static Color AccentFor(StageDefinition definition)
        {
            switch (definition.Id)
            {
                case StageRegistry.NileCornicheId:
                    return new Color(.1f, .75f, .95f);
                case StageRegistry.DowntownId:
                    return new Color(1f, .45f, .15f);
                case StageRegistry.GizaId:
                    return new Color(1f, .72f, .2f);
                case StageRegistry.RingRoadId:
                    return new Color(1f, .2f, .45f);
                default:
                    return new Color(.55f, .2f, 1f);
            }
        }

        private static Color Dim(Color color) =>
            new(color.r * .35f, color.g * .35f, color.b * .35f, 1f);

        private static Image CreateImage(
            Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image))
                .GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax =
                new Vector2(.5f, .5f);
            image.rectTransform.pivot = new Vector2(.5f, .5f);
            image.rectTransform.anchoredPosition = position;
            image.rectTransform.sizeDelta = size;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateButton(
            Transform parent, string name, Vector2 anchor, Vector2 offset,
            Vector2 size, out Text label)
        {
            var image = CreateImage(parent, name, offset, size,
                new Color(.42f, .025f, .82f, .96f));
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = anchor;
            label = CreateText(image.transform, name + " Label", Vector2.zero,
                size - new Vector2(12f, 8f), 20, FontStyle.Bold);
            return image.rectTransform;
        }

        private static Text CreateText(
            Transform parent, string name, Vector2 anchoredPosition,
            Vector2 size, int fontSize, FontStyle style)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text))
                .GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax =
                new Vector2(.5f, .5f);
            text.rectTransform.pivot = new Vector2(.5f, .5f);
            text.rectTransform.anchoredPosition = anchoredPosition;
            text.rectTransform.sizeDelta = size;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = fontSize;
            text.raycastTarget = false;
            return text;
        }

        private static bool Contains(RectTransform rect, Vector2 screenPoint) =>
            rect != null && rect.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);

        private void ApplySafeArea()
        {
            var safe = Screen.safeArea;
            if (safe == lastSafeArea && Screen.width == lastScreenWidth &&
                Screen.height == lastScreenHeight)
                return;
            lastSafeArea = safe;
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            RaceHudLayoutPolicy.SafeAreaAnchors(
                safe, Screen.width, Screen.height, out var anchorMin, out var anchorMax);
            safeRoot.anchorMin = anchorMin;
            safeRoot.anchorMax = anchorMax;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        }
    }
}
