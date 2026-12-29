using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Finds authored Cairo building roots after track generation and decorates each once with
    /// tracked roadside-clutter Resources. It retries undiscovered/temporarily unstaged buildings
    /// but never falls back to generated geometry.
    ///
    /// Q1-TRACK-001 corridor guard: clutter (planter / crate stack / cafe table) is
    /// decoration and may only exist attached to a building behind the guardrail
    /// (inner face at 9.5m from the centerline; drivable half-width 7m). A building
    /// is decorated only when the track centerline is known, the placed clutter's
    /// actual renderer bounds clear 9.5m from every centerline segment, and its
    /// colliders are stripped — the building's own collision box remains the only
    /// collidable volume. Clutter that would enter the corridor is destroyed and
    /// logged, never left as a visual narrowing or surprise collision.
    /// </summary>
    public sealed class CairoRoadsideClutterRuntimePass : MonoBehaviour
    {
        public const float GuardrailInnerFaceOffset = CairoAuthoredTrackDressing.GuardrailInnerFaceOffset;
        public const string ClutterNamePrefix = "Authored Cairo Roadside";

        private const float InitialScanDelaySeconds = .75f;
        private const float RescanSeconds = 1.0f;
        private const int WaypointCount = 72;
        private readonly HashSet<GameObject> decoratedBuildings = new();
        private float nextScanAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<CairoRoadsideClutterRuntimePass>() != null)
                return;

            var host = new GameObject("AFAREET UART005 ROADSIDE CLUTTER PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoRoadsideClutterRuntimePass>();
        }

        private void Awake()
        {
            nextScanAt = Time.unscaledTime + InitialScanDelaySeconds;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScanAt) return;
            nextScanAt = Time.unscaledTime + RescanSeconds;
            DecoratePendingBuildings();
        }

        private void DecoratePendingBuildings()
        {
            var centerline = ResolveCenterline();
            if (centerline == null) return;

            var transforms = FindObjectsByType<Transform>(FindObjectsSortMode.None);
            foreach (var candidate in transforms)
            {
                if (candidate == null ||
                    !candidate.name.StartsWith("AUTHORED CAIRO BUILDING", StringComparison.Ordinal))
                    continue;

                var candidateObject = candidate.gameObject;
                if (decoratedBuildings.Contains(candidateObject))
                    continue;

                // The building itself must stand behind the guardrail before any
                // clutter is attached to its road-facing facade.
                if (MinDistanceToCenterlineXZ(candidate.position, centerline) <= GuardrailInnerFaceOffset)
                {
                    decoratedBuildings.Add(candidateObject);
                    Debug.LogError(
                        $"AFAREET_Q1_CLUTTER_SKIPPED_BUILDING_IN_CORRIDOR name={candidate.name}");
                    continue;
                }

                if (!CairoAuthoredRoadsideClutter.TryDecorateBuilding(candidate))
                    continue;

                decoratedBuildings.Add(candidateObject);
                EnforceClutterCorridorGuard(candidate, centerline);
            }
        }

        private static void EnforceClutterCorridorGuard(Transform buildingRoot, Vector3[] centerline)
        {
            foreach (var child in buildingRoot.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child == buildingRoot ||
                    !child.name.StartsWith(ClutterNamePrefix, StringComparison.Ordinal))
                    continue;

                CairoAuthoredTrackDressing.StripColliders(child.gameObject);

                if (!TryGetRendererBounds(child.gameObject, out var bounds))
                    continue;

                var clearance = BoundsClearanceFromCenterlineXZ(bounds, centerline);
                if (clearance >= GuardrailInnerFaceOffset)
                    continue;

                Debug.LogError(
                    $"AFAREET_Q1_CLUTTER_REMOVED_IN_CORRIDOR name={child.name} " +
                    $"building={buildingRoot.name} clearance={clearance:F2} required={GuardrailInnerFaceOffset:F2}");
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            var found = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                if (!found)
                {
                    bounds = renderer.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return found;
        }

        private static Vector3[] ResolveCenterline()
        {
            var centerline = new Vector3[WaypointCount];
            for (var i = 0; i < WaypointCount; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) return null;
                centerline[i] = waypoint.transform.position;
            }
            return centerline;
        }

        /// <summary>
        /// Worst-case horizontal clearance of a bounds volume from the closed
        /// centerline loop: center distance minus the bounds' horizontal radius.
        /// </summary>
        public static float BoundsClearanceFromCenterlineXZ(Bounds bounds, Vector3[] centerline)
        {
            var horizontalRadius = Mathf.Sqrt(
                bounds.extents.x * bounds.extents.x + bounds.extents.z * bounds.extents.z);
            return MinDistanceToCenterlineXZ(bounds.center, centerline) - horizontalRadius;
        }

        public static bool IsBehindGuardrail(Bounds bounds, Vector3[] centerline) =>
            centerline != null && centerline.Length >= 2 &&
            BoundsClearanceFromCenterlineXZ(bounds, centerline) >= GuardrailInnerFaceOffset;

        public static float MinDistanceToCenterlineXZ(Vector3 point, Vector3[] centerline)
        {
            if (centerline == null || centerline.Length == 0) return float.PositiveInfinity;
            if (centerline.Length == 1) return DistanceXZ(point, centerline[0]);

            var min = float.PositiveInfinity;
            for (var i = 0; i < centerline.Length; i++)
            {
                var a = centerline[i];
                var b = centerline[(i + 1) % centerline.Length];
                min = Mathf.Min(min, DistanceToSegmentXZ(point, a, b));
            }
            return min;
        }

        public static float DistanceToSegmentXZ(Vector3 point, Vector3 a, Vector3 b)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z);
            var ap = new Vector2(point.x - a.x, point.z - a.z);
            var lengthSquared = ab.sqrMagnitude;
            var t = lengthSquared <= .000001f ? 0f : Mathf.Clamp01(Vector2.Dot(ap, ab) / lengthSquared);
            var closest = new Vector2(a.x, a.z) + ab * t;
            return Vector2.Distance(new Vector2(point.x, point.z), closest);
        }

        private static float DistanceXZ(Vector3 a, Vector3 b) =>
            Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
