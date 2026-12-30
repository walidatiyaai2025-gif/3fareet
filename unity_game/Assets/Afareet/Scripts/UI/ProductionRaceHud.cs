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
            positionText.text = RuntimeLocalization.Display(race.FieldSize > 1
                ? $"{RuntimeLocalization.LogicalText("position")}  {RaceHudLayoutPolicy.ClampPosition(race.Position)}/{race.FieldSize}"
                : $"{RuntimeLocalization.LogicalText("position")}  --");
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

            positionText = Panel("Position", new Vector2(24, -24), new Vector2(210, 58), TextAnchor.MiddleCenter, true);
            timeText = Panel("Time", new Vector2(-24, -24), new Vector2(210, 58), TextAnchor.MiddleCenter, false);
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
