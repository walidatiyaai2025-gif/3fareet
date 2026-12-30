using UnityEngine;

namespace Afareet.World
{
    public sealed class StartLineLightPass : MonoBehaviour
    {
        private bool built;
        private Transform builtForAnchor;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<StartLineLightPass>() != null) return;
            var host = new GameObject("AFAREET START LINE LIGHT PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<StartLineLightPass>();
        }

        private void Update()
        {
            if (built && builtForAnchor != null) return;
            built = false;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var waypoint = GameObject.Find("Waypoint 00");
            if (waypoint == null) return;

            var anchor = waypoint.transform;
            AddLight(anchor, -6.2f, new Color(.52f, .02f, 1f));
            AddLight(anchor, 6.2f, new Color(.02f, .82f, 1f));
            builtForAnchor = anchor;
            built = true;
        }

        private static void AddLight(Transform anchor, float side, Color color)
        {
            var light = new GameObject("Start Spirit Light").AddComponent<Light>();
            light.transform.position = anchor.position + anchor.right * side + Vector3.up * 3.2f;
            light.transform.SetParent(anchor, true);
            light.type = LightType.Point;
            light.color = color;
            light.range = 9f;
            light.intensity = 4.2f;
        }
    }
}
