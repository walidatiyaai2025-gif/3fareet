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
        private Text timeText;
        private Text wrongWayText;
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

            // Speed/spirit are owned solely by the RacePolishHud gauge;
            // drawing them here too gave two speed readouts and three
            // SPIRIT readouts on device (playtest declutter).
        }

        private void RefreshTelemetry()
        {
            // Position is integrated into the minimap header
            // (RacePolishHud); no separate position panel any more.
            var wrongWay = race.IsPlayerWrongWay;
            if (wrongWayText.transform.parent.gameObject.activeSelf != wrongWay)
                wrongWayText.transform.parent.gameObject.SetActive(wrongWay);
            if (wrongWay)
                wrongWayText.text = RuntimeLocalization.Text("wrong_way");
            timeText.text = RaceHudLayoutPolicy.FormatRaceTime(race.RaceTime);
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

            // Single top-right row: time chip (84x40) left of the PHOTO
            // and pause-icon visuals (RaceHudLayoutPolicy.TimePanelRect:
            // right edge 184 units from the safe right edge).
            timeText = Panel("Time", new Vector2(-184, -RaceHudLayoutPolicy.TopMargin),
                new Vector2(84, RaceHudLayoutPolicy.TopPanelHeight),
                TextAnchor.MiddleCenter, false, fontSize: 18);
            wrongWayText = Panel("Wrong Way", new Vector2(0, -72), new Vector2(300, 44), TextAnchor.MiddleCenter, true, fontSize: 22);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchorMin =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchorMax =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().pivot =
                new Vector2(.5f, 1f);
            wrongWayText.transform.parent.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(0f, -72f);
            wrongWayText.color = new Color(1f, .45f, .3f, 1f);
            wrongWayText.transform.parent.gameObject.SetActive(false);

        }

        private Text Panel(string panelName, Vector2 offset, Vector2 size, TextAnchor alignment, bool left, bool bottom = false, int fontSize = 18)
        {
            var image = CreateImage(panelName, safeRoot,
                new Color(.018f, .012f, .045f, RaceHudLayoutPolicy.GlassAlpha));
            var anchor = new Vector2(left ? 0f : 1f, bottom ? 0f : 1f);
            SetAnchored(image.rectTransform, offset, size, anchor, anchor);

            var text = new GameObject(panelName + " Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(image.transform, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(4, 2);
            text.rectTransform.offsetMax = new Vector2(-4, -2);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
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
