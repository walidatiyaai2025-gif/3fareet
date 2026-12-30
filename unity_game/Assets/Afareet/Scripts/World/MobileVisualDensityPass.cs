using UnityEngine;

namespace Afareet.World
{
    public sealed class MobileVisualDensityPass : MonoBehaviour
    {
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Application.isMobilePlatform) return;
            if (FindFirstObjectByType<MobileVisualDensityPass>() != null) return;
            var host = new GameObject("AFAREET MOBILE VISUAL DENSITY PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<MobileVisualDensityPass>();
        }

        private void Update()
        {
            // Throttled rescan (DisablePair is idempotent): clusters are
            // rebuilt per stage, and stages without them must not pay a
            // full-scene Transform scan every frame.
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Cairo Skyline Cluster" || t.childCount < 10) continue;
                DisablePair(t, 0);
                DisablePair(t, t.childCount - 2);
            }
        }

        private static void DisablePair(Transform root, int index)
        {
            if (index < 0 || index + 1 >= root.childCount) return;
            root.GetChild(index).gameObject.SetActive(false);
            root.GetChild(index + 1).gameObject.SetActive(false);
        }
    }
}
