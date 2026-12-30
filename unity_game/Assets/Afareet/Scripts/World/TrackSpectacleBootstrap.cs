using UnityEngine;

namespace Afareet.World
{
    public sealed class TrackSpectacleBootstrap : MonoBehaviour
    {
        private Transform builtForAnchor;
        private TrackSpectacle spectacle;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<TrackSpectacleBootstrap>() != null) return;
            var host = new GameObject("3FAREET_VISUAL_BOOTSTRAP");
            DontDestroyOnLoad(host);
            host.AddComponent<TrackSpectacleBootstrap>();
        }

        private void Update()
        {
            if (builtForAnchor != null) return;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var first = GameObject.Find("Waypoint 00");
            if (first == null) return;
            var track = new TrackRuntime();
            for (var i = 0; i < 72; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) break;
                track.Waypoints.Add(waypoint.transform);
            }
            if (track.Waypoints.Count == 0) return;
            // Previous stage's spectacle root is a child of this host;
            // clear it so banners/arches do not strand at old coords.
            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            if (spectacle == null)
                spectacle = gameObject.AddComponent<TrackSpectacle>();
            spectacle.Build(track);
            builtForAnchor = first.transform;
        }
    }
}
