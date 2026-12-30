using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Shared uGUI building blocks for the menu layer, following the
    /// StageSelectOverlay pattern: runtime-built canvas, manual pointer
    /// handling (the runtime has no EventSystem), safe-area root.
    /// Original Afareet night-violet/gold styling throughout.
    /// </summary>
    internal static class MenuUiKit
    {
        public static readonly Color PanelColor = new(.012f, .008f, .05f, .97f);
        public static readonly Color CardColor = new(.07f, .05f, .16f, .98f);
        public static readonly Color CardLockedColor = new(.04f, .035f, .07f, .98f);
        public static readonly Color AccentViolet = new(.55f, .2f, 1f);
        public static readonly Color AccentGold = new(1f, .78f, .25f);
        public static readonly Color AccentCyan = new(.1f, .75f, .95f);
        public static readonly Color TextDim = new(.75f, .8f, .95f);
        public static readonly Color TextGood = new(.65f, .95f, .75f);
        public static readonly Color TextBad = new(1f, .55f, .45f);
        public static readonly Color ButtonColor = new(.42f, .025f, .82f, .96f);
        public static readonly Color ButtonAltColor = new(.10f, .06f, .24f, .96f);

        public static RectTransform CreateCanvasRoot(
            Transform parent, string name, int sortingOrder)
        {
            var canvasObject = new GameObject(
                name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = .5f;

            var safeRoot = new GameObject("Safe Area", typeof(RectTransform))
                .GetComponent<RectTransform>();
            safeRoot.SetParent(canvasObject.transform, false);
            safeRoot.anchorMin = Vector2.zero;
            safeRoot.anchorMax = Vector2.one;
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
            return safeRoot;
        }

        public static GameObject CreatePanel(
            Transform parent, string name, Color color)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = panel.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        public static Image CreateImage(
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

        public static Text CreateText(
            Transform parent, string name, Vector2 anchoredPosition,
            Vector2 size, int fontSize, FontStyle style,
            TextAnchor alignment = TextAnchor.MiddleCenter)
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
            text.alignment = alignment;
            text.color = Color.white;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = fontSize;
            text.raycastTarget = false;
            return text;
        }

        public static RectTransform CreateButton(
            Transform parent, string name, Vector2 position, Vector2 size,
            Color color, int fontSize, out Text label)
        {
            var image = CreateImage(parent, name, position, size, color);
            label = CreateText(image.transform, name + " Label", Vector2.zero,
                size - new Vector2(12f, 8f), fontSize, FontStyle.Bold);
            return image.rectTransform;
        }

        /// <summary>Diamond pips (difficulty / upgrade level), Afareet style.</summary>
        public static void CreatePips(
            Transform parent, int filled, int total, Color accent, Vector2 center,
            float spacing = 22f, float size = 13f)
        {
            for (var i = 0; i < total; i++)
            {
                var pip = CreateImage(parent, "Pip",
                    center + new Vector2((i - (total - 1) * .5f) * spacing, 0f),
                    new Vector2(size, size),
                    i < filled ? accent : new Color(.25f, .25f, .35f));
                pip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
        }

        public static bool Contains(RectTransform rect, Vector2 screenPoint) =>
            rect != null && rect.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);

        /// <summary>Localised string picker: Arabic when the runtime locale
        /// is Arabic, English otherwise. The Arabic argument is a complete
        /// logical-order line (interpolated numbers/names included) and is
        /// shaped into RTL visual order here, at the shared boundary, so
        /// callers never shape text themselves. Pass logical text only —
        /// never an already-shaped RuntimeLocalization.Text result.</summary>
        public static string L(string arabic, string english) =>
            RuntimeLocalization.IsRtl
                ? RuntimeLocalization.Display(arabic)
                : english;
    }
}
