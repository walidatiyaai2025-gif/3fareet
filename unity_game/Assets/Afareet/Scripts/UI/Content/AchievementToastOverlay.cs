using System.Collections.Generic;
using Afareet.UI.Menu;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Content
{
    /// <summary>
    /// Achievement / leaderboard toasts. Self-installing, sorting above
    /// the menu and race flow but below nothing critical; purely
    /// presentational (no input), auto-dismisses, queues in order.
    /// Reduced motion removes the slide-in.
    /// </summary>
    public sealed class AchievementToastOverlay : MonoBehaviour
    {
        private struct Toast
        {
            public string Title;
            public string Body;
        }

        private static AchievementToastOverlay instance;
        private static readonly Queue<Toast> Pending = new();

        private RectTransform card;
        private Text titleLabel;
        private Text bodyLabel;
        private float shownUntil;
        private float slideFrom;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => EnsureInstance();

        private static AchievementToastOverlay EnsureInstance()
        {
            if (instance != null)
                return instance;
            instance = FindFirstObjectByType<AchievementToastOverlay>();
            if (instance != null)
                return instance;
            var host = new GameObject("AFAREET CONTENT TOASTS");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<AchievementToastOverlay>();
            return instance;
        }

        private const int MaxPendingToasts = 3;

        /// <summary>Queue a generic toast (leaderboard rank, etc.).
        /// One banner at a time, duplicates coalesced, queue capped so a
        /// burst of unlocks cannot banner-spam the race.</summary>
        public static void EnqueueMessage(string title, string body)
        {
            Enqueue(new Toast { Title = title, Body = body });
            EnsureInstance();
        }

        private static void Enqueue(Toast toast)
        {
            foreach (var pending in Pending)
                if (pending.Title == toast.Title && pending.Body == toast.Body)
                    return;
            while (Pending.Count >= MaxPendingToasts)
                Pending.Dequeue();
            Pending.Enqueue(toast);
        }

        private void Awake()
        {
            if (instance == null)
                instance = this;
            var root = MenuUiKit.CreateCanvasRoot(transform, "Toast Canvas", 160);
            // Bottom-centre above the touch row
            // (RaceHudLayoutPolicy.ToastRect). At the old top-centre spot
            // the banner covered the menu title / start lights.
            var image = MenuUiKit.CreateImage(
                root, "Toast Card", new Vector2(0f, -178f),
                new Vector2(560f, 92f), new Color(.05f, .03f, .14f, .96f));
            card = image.rectTransform;
            MenuUiKit.CreateImage(
                card, "Gold Rule", new Vector2(0f, 44f),
                new Vector2(560f, 4f), MenuUiKit.AccentGold);
            titleLabel = MenuUiKit.CreateText(
                card, "Toast Title", new Vector2(0f, 20f),
                new Vector2(520f, 32f), 18, FontStyle.Bold);
            titleLabel.color = MenuUiKit.AccentGold;
            bodyLabel = MenuUiKit.CreateText(
                card, "Toast Body", new Vector2(0f, -18f),
                new Vector2(520f, 40f), 24, FontStyle.Bold);
            card.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        private void Update()
        {
            // Achievement unlocks recorded by the store become toasts.
            while (AchievementStore.TryDequeueToast(out var id))
            {
                var definition = AchievementCatalog.Find(id);
                if (definition == null)
                    continue;
                Enqueue(new Toast
                {
                    Title = ContentLocalization.Text("achievement_unlocked"),
                    Body = ContentLocalization.Text(definition.NameKey)
                });
            }

            if (card.gameObject.activeSelf)
            {
                var reduced = PlayerPrefs.GetInt(
                    Vehicle.HapticsSettings.ReducedMotionKey, 0) == 1;
                if (!reduced && slideFrom > 0f)
                {
                    slideFrom = Mathf.Max(
                        0f, slideFrom - Time.unscaledDeltaTime * 420f);
                    card.anchoredPosition =
                        new Vector2(0f, -178f - slideFrom);
                }
                if (Time.unscaledTime < shownUntil)
                    return;
                card.gameObject.SetActive(false);
            }

            if (Pending.Count == 0)
                return;
            var toast = Pending.Dequeue();
            titleLabel.text = toast.Title;
            bodyLabel.text = toast.Body;
            slideFrom = 90f;
            card.anchoredPosition = new Vector2(0f, -268f);
            card.gameObject.SetActive(true);
            shownUntil = Time.unscaledTime + 3.6f;
            Vehicle.AudioSettings.RequestUiClick();
        }
    }
}
