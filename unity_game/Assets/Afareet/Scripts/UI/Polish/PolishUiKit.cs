using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Polish
{
    /// <summary>Shared uGUI construction helpers for the polish overlays,
    /// matching ProductionRaceHud's canvas conventions (1280x720 reference,
    /// LegacyRuntime font, raycast-transparent).</summary>
    internal static class PolishUiKit
    {
        public static RectTransform CreateCanvas(Transform parent, string name,
            int sortingOrder)
        {
            var canvasObject = new GameObject(name, typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = new GameObject("Safe Area", typeof(RectTransform))
                .GetComponent<RectTransform>();
            root.SetParent(canvasObject.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            return root;
        }

        public static void ApplySafeArea(RectTransform root, ref Rect lastSafe,
            ref int lastWidth, ref int lastHeight)
        {
            var safe = Screen.safeArea;
            if (safe == lastSafe && Screen.width == lastWidth &&
                Screen.height == lastHeight)
                return;
            lastSafe = safe;
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            RaceHudLayoutPolicy.SafeAreaAnchors(safe, Screen.width,
                Screen.height, out var min, out var max);
            root.anchorMin = min;
            root.anchorMax = max;
            root.offsetMin = root.offsetMax = Vector2.zero;
        }

        public static Image Image(Transform parent, string name, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image))
                .GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(Transform parent, string name, int fontSize,
            Color color, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text))
                .GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(10, fontSize * 3 / 4);
            text.resizeTextMaxSize = fontSize;
            return text;
        }

        /// <summary>Anchors a rect by its centre in reference space
        /// (origin bottom-left of the safe root).</summary>
        public static void Place(RectTransform rect, Vector2 centre, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = centre;
            rect.sizeDelta = size;
        }

        public static void PlaceInParent(RectTransform rect, Vector2 centre,
            Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = centre;
            rect.sizeDelta = size;
        }

        /// <summary>Procedural ring sprite for gauge arc / lamps / dots:
        /// soft-edged disc with a transparent centre when innerRadius &gt; 0.
        /// Original, generated — no texture assets.</summary>
        private static Sprite discSprite;
        private static Sprite ringSprite;

        public static Sprite Disc()
        {
            if (discSprite == null) discSprite = BuildSprite(0f);
            return discSprite;
        }

        public static Sprite Ring()
        {
            if (ringSprite == null) ringSprite = BuildSprite(0.72f);
            return ringSprite;
        }

        private static Sprite BuildSprite(float innerRadius01)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = innerRadius01 > 0f ? "AFAREET_POLISH_RING" : "AFAREET_POLISH_DISC",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            var centre = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x - centre) / centre;
                var dy = (y - centre) / centre;
                var radius = Mathf.Sqrt(dx * dx + dy * dy);
                var alpha = 1f - Mathf.SmoothStep(0.92f, 1f, radius);
                if (innerRadius01 > 0f)
                    alpha *= Mathf.SmoothStep(innerRadius01 - 0.06f,
                        innerRadius01 + 0.02f, radius);
                pixels[y * size + x] = new Color32(255, 255, 255,
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), size);
        }
    }
}
