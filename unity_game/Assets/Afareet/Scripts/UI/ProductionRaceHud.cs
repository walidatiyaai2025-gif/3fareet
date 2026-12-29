using Afareet.Race;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI
{
    public sealed class ProductionRaceHud : MonoBehaviour
    {
        private const float TelemetryRefreshIntervalSeconds = .1f;

        private ArcadeCarController player;
        private RaceDirector race;
        private RectTransform safeRoot;
        private Text positionText;
        private Text timeText;
        private Text speedText;
        private Text spiritText;
        private Text wrongWayText;
        private Image spiritFill;
        private Rect lastSafeArea;
        private int lastScreenWidth;
        private int lastScreenHeight;
        private float nextTelemetryRefreshTime;
        private float nextResolveScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<ProductionRaceHud>() != null) return;
            var host = new GameObject("AFAREET PRODUCTION RACE HUD");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<ProductionRaceHud>();
        }

        private void Update()
        {
            if (!ResolveRuntime()) return;
            if (safeRoot == null) BuildHud();
            ApplySafeArea();

            // Telemetry is driving-frame furniture only: it must not cover
            // the start screen or sit behind the pause/results panels.
            var telemetryVisible = RaceHudLayoutPolicy.TelemetryVisible(race.Phase, race.IsPaused);
            if (safeRoot.gameObject.activeSelf != telemetryVisible)
                safeRoot.gameObject.SetActive(telemetryVisible);
            if (!telemetryVisible) return;

            // The visible values are rounded/formatted, while position evaluation builds
            // ranking snapshots. Refresh those strings at 10 Hz instead of doing allocation-heavy
            // formatting and ranking work every rendered frame.
            var now = Time.unscaledTime;
            if (now + .0001f >= nextTelemetryRefreshTime)
            {
                RefreshTelemetry();
                nextTelemetryRefreshTime = now + TelemetryRefreshIntervalSeconds;
            }

            // Preserve frame-responsive Spirit animation without allocating formatted text.
            if (spiritFill != null)
                spiritFill.fillAmount = Mathf.Clamp01(player.NitroEnergy);
        }

        private void RefreshTelemetry()
        {
            positionText.text = race.FieldSize > 1
                ? $"{RuntimeLocalization.Text("position")}  {RaceHudLayoutPolicy.ClampPosition(race.Position)}/{race.FieldSize}"
                : $"{RuntimeLocalization.Text("position")}  --";
            var wrongWay = race.IsPlayerWrongWay;
            if (wrongWayText.transform.parent.gameObject.activeSelf != wrongWay)
                wrongWayText.transform.parent.gameObject.SetActive(wrongWay);
            if (wrongWay)
                wrongWayText.text = RuntimeLocalization.Text("wrong_way");
            timeText.text = RaceHudLayoutPolicy.FormatRaceTime(race.RaceTime);
            speedText.text = $"{RaceHudLayoutPolicy.FormatSpeedKph(player.SpeedKph)}\n{RuntimeLocalization.Text("speed_unit")}";
            spiritText.text = $"{RuntimeLocalization.Text("spirit")}  {RaceHudLayoutPolicy.SpiritPercent(player.NitroEnergy)}%";
            // Spirit drains toward the reading direction in RTL locales.
            spiritFill.fillOrigin = RuntimeLocalization.IsRtl ? 1 : 0;
        }

        private bool ResolveRuntime()
        {
            if ((player == null || race == null) &&
                Time.unscaledTime < nextResolveScan)
                return player != null && race != null;
            nextResolveScan = Time.unscaledTime + 0.25f;
            if (player == null)
            {
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero != null) player = hero.GetComponent<ArcadeCarController>();
            }
            if (race == null) race = FindFirstObjectByType<RaceDirector>();
            return player != null && race != null;
        }

        private void BuildHud()
        {
            var canvasObject = new GameObject("Production HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = .5f;

            safeRoot = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safeRoot.SetParent(canvasObject.transform, false);
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;

            positionText = Panel("Position", new Vector2(24, -24), new Vector2(210, 58), TextAnchor.MiddleCenter, true);
            timeText = Panel("Time", new Vector2(-24, -24), new Vector2(210, 58), TextAnchor.MiddleCenter, false);
            // Bottom panels start above the touch-control row (see
            // RaceHudLayoutPolicy) instead of underneath the driver's thumbs.
            speedText = Panel("Speed", new Vector2(-24, RaceHudLayoutPolicy.BottomPanelBottom), new Vector2(230, 105), TextAnchor.MiddleCenter, false, true);
            spiritText = Panel("Spirit", new Vector2(24, RaceHudLayoutPolicy.BottomPanelBottom), new Vector2(275, 74), TextAnchor.UpperCenter, true, true);
            wrongWayText = Panel("Wrong Way", new Vector2(0, -110), new Vector2(420, 64), TextAnchor.MiddleCenter, true);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchorMin =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchorMax =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().pivot =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(0f, -110f);
            wrongWayText.color = new Color(1f, .35f, .2f, 1f);
            wrongWayText.fontSize = 30;
            wrongWayText.transform.parent.gameObject.SetActive(false);

            var fillBg = CreateImage("Spirit Bar BG", spiritText.transform.parent, new Color(.03f, .02f, .08f, .94f));
            SetAnchored(fillBg.rectTransform, new Vector2(16, 12), new Vector2(243, 16), new Vector2(0, 0), new Vector2(0, 0));
            spiritFill = CreateImage("Spirit Bar Fill", fillBg.transform, new Color(.54f, .05f, 1f, 1f));
            spiritFill.type = Image.Type.Filled;
            spiritFill.fillMethod = Image.FillMethod.Horizontal;
            spiritFill.fillOrigin = 0;
            spiritFill.rectTransform.anchorMin = Vector2.zero;
            spiritFill.rectTransform.anchorMax = Vector2.one;
            spiritFill.rectTransform.offsetMin = spiritFill.rectTransform.offsetMax = Vector2.zero;
        }

        private Text Panel(string panelName, Vector2 offset, Vector2 size, TextAnchor alignment, bool left, bool bottom = false)
        {
            var image = CreateImage(panelName, safeRoot, new Color(.018f, .012f, .045f, .88f));
            var anchor = new Vector2(left ? 0f : 1f, bottom ? 0f : 1f);
            SetAnchored(image.rectTransform, offset, size, anchor, anchor);

            var text = new GameObject(panelName + " Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(image.transform, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(8, 6);
            text.rectTransform.offsetMax = new Vector2(-8, -6);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = bottom ? 26 : 22;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = Color.white;
            // Long Arabic labels shrink to fit their panel instead of
            // overflowing it; the clamp keeps them readable.
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = RaceHudLayoutPolicy.ScaledFontSize(text.fontSize, RaceHudLayoutPolicy.MinimumTextScale);
            text.resizeTextMaxSize = text.fontSize;
            text.raycastTarget = false;
            return text;
        }

        private static Image CreateImage(string objectName, Transform parent, Color color)
        {
            var image = new GameObject(objectName, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void SetAnchored(RectTransform rect, Vector2 offset, Vector2 size, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = new Vector2(min.x, min.y);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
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
    }
}
