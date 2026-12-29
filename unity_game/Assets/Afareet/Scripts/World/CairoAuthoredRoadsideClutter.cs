using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Places tracked UART-005 roadside-clutter Resources around authored Cairo buildings.
    /// This adapter never creates Mesh data or primitives; it only instantiates Unity-imported
    /// source models staged from the tracked Cairo street-kit source directory.
    /// </summary>
    public static class CairoAuthoredRoadsideClutter
    {
        // ---- Q1-TRACK-001 corridor contract (NFS instructions sections 1/2) ----
        // Crates/planters/cafe furniture are decoration and live behind the
        // guardrail only: every placed instance must clear the 9.5m
        // guardrail inner face by its own horizontal half-extent, measured
        // to the nearest centreline segment, and must be non-collidable.
        // Half-extents are the conservative max(|min|,|max|) over x/z from
        // the tracked OBJ sources, so rotation cannot swing a corner in:
        //   V1 SM_Prop_CairoPlanter_A    x/z +/-.54
        //   V2 SM_Prop_CairoCrateStack_A x -.47..55, z -.35..38
        //   V3 SM_Prop_CairoCafeTable_A  x +/-1.08, z +/-.58
        public const float GuardrailInnerFaceOffset =
            CairoAuthoredStreetKit.Q1GuardrailInnerFaceOffset;
        private static readonly float[] VariantHalfExtents = { .54f, .55f, 1.08f };
        private const float SecondaryPlanterScale = .92f;

        public static float VariantHalfExtent(int variant) =>
            VariantHalfExtents[Mathf.Clamp(variant, 0, VariantHalfExtents.Length - 1)];

        /// <summary>Minimum centreline distance for a clutter centre so no
        /// part of it crosses the guardrail face.</summary>
        public static float RequiredCenterlineClearance(int variant) =>
            GuardrailInnerFaceOffset + VariantHalfExtent(variant);

        public static bool IsClearOfGuardrailCorridor(float distanceToCenterline, int variant) =>
            distanceToCenterline >= RequiredCenterlineClearance(variant) - .0001f;

        /// <summary>Horizontal (XZ) distance from a point to a centreline
        /// segment. Segment distance, not waypoint distance: at a segment
        /// midpoint the nearest waypoint overstates clearance by metres.</summary>
        public static float DistanceToCenterlineSegment(Vector3 point, Vector3 start, Vector3 end)
        {
            var segment = new Vector2(end.x - start.x, end.z - start.z);
            var lengthSquared = segment.sqrMagnitude;
            var t = lengthSquared <= .000001f
                ? 0f
                : Mathf.Clamp01(((point.x - start.x) * segment.x +
                                 (point.z - start.z) * segment.y) / lengthSquared);
            var closest = new Vector2(start.x + segment.x * t, start.z + segment.y * t);
            return Vector2.Distance(new Vector2(point.x, point.z), closest);
        }

        private const string ResourceRoot = "Art/TracksEnvironments/CairoStreetKit/Generated";
        private static readonly string[] ClutterPaths =
        {
            ResourceRoot + "/SM_Prop_CairoPlanter_A",
            ResourceRoot + "/SM_Prop_CairoCrateStack_A",
            ResourceRoot + "/SM_Prop_CairoCafeTable_A"
        };

        private static readonly HashSet<string> MissingLogged = new(StringComparer.Ordinal);
        private static bool activationLogged;

        public static bool TryDecorateBuilding(Transform buildingRoot)
        {
            if (buildingRoot == null) throw new ArgumentNullException(nameof(buildingRoot));

            var frontFacade = FindFrontFacade(buildingRoot);
            if (frontFacade == null)
                return false;

            var width = Mathf.Max(5f, Mathf.Abs(frontFacade.localPosition.z) * 2f);
            var primaryVariant = StableVariantIndex(buildingRoot.position, width, ClutterPaths.Length, 73);

            // Q1 placement guard, evaluated on the intended world position
            // before anything is instantiated. Fail closed while the track
            // centreline is unavailable (returning false lets the runtime
            // pass retry); a corridor violation is terminal for this static
            // building, so it returns true to stop the retry loop.
            var primaryLocalPosition = PrimaryPosition(primaryVariant, width, -width * .5f);
            var guard = EvaluateCorridorGuard(
                buildingRoot.TransformPoint(primaryLocalPosition), primaryVariant);
            if (guard == CorridorGuard.NoCenterline)
                return false;
            if (guard == CorridorGuard.Rejected)
                return true;
            var primarySource = Resources.Load<GameObject>(ClutterPaths[primaryVariant]);
            if (primarySource == null)
            {
                Missing(ClutterPaths[primaryVariant]);
                return false;
            }

            var frontZ = -width * .5f;
            var primary = UnityEngine.Object.Instantiate(primarySource, buildingRoot, false);
            primary.name = $"Authored Cairo Roadside Clutter V{primaryVariant + 1}";
            primary.transform.localPosition = primaryLocalPosition;
            primary.transform.localRotation = PrimaryRotation(primaryVariant);
            primary.transform.localScale = Vector3.one;
            StripImportedColliders(primary);

            // Wider shopfronts receive one planter on the opposite side unless the planter is
            // already the primary selection. This remains deterministic and source-backed.
            var secondaryLocalPosition = new Vector3(-width * .30f, 0f, frontZ - .72f);
            if (width >= 7.5f && primaryVariant != 0 &&
                EvaluateCorridorGuard(
                    buildingRoot.TransformPoint(secondaryLocalPosition), 0,
                    VariantHalfExtent(0) * SecondaryPlanterScale) == CorridorGuard.Clear)
            {
                var planterSource = Resources.Load<GameObject>(ClutterPaths[0]);
                if (planterSource == null)
                {
                    // Primary is already placed; returning false here would
                    // make the runtime pass retry and stack duplicate primaries.
                    Missing(ClutterPaths[0]);
                }
                else
                {
                    var planter = UnityEngine.Object.Instantiate(planterSource, buildingRoot, false);
                    planter.name = "Authored Cairo Roadside Planter Secondary";
                    planter.transform.localPosition = secondaryLocalPosition;
                    planter.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    planter.transform.localScale = Vector3.one * SecondaryPlanterScale;
                    StripImportedColliders(planter);
                }
            }

            if (!activationLogged)
            {
                activationLogged = true;
                Debug.Log(
                    "AFAREET_UART005_ROADSIDE_CLUTTER_ACTIVE sources=3 " +
                    "selection=stable-building-hash geometry=tracked-obj playerMaterials=source-authored primitives=false");
            }

            return true;
        }

        private enum CorridorGuard { Clear, Rejected, NoCenterline }

        private static Transform[] cachedWaypoints;
        private static bool corridorRejectionLogged;
        private static bool noCenterlineLogged;

        private static CorridorGuard EvaluateCorridorGuard(
            Vector3 worldPosition, int variant, float halfExtentOverride = -1f)
        {
            var waypoints = ResolveWaypoints();
            if (waypoints == null)
            {
                if (!noCenterlineLogged)
                {
                    noCenterlineLogged = true;
                    Debug.LogWarning(
                        "AFAREET_Q1_CLUTTER_GUARD_WAITING centreline waypoints not found; " +
                        "roadside clutter placement deferred, nothing placed unchecked");
                }
                return CorridorGuard.NoCenterline;
            }

            var nearest = float.MaxValue;
            for (var i = 0; i < waypoints.Length; i++)
            {
                var distance = DistanceToCenterlineSegment(
                    worldPosition,
                    waypoints[i].position,
                    waypoints[(i + 1) % waypoints.Length].position);
                if (distance < nearest) nearest = distance;
            }

            var halfExtent = halfExtentOverride >= 0f
                ? halfExtentOverride
                : VariantHalfExtent(variant);
            if (nearest >= GuardrailInnerFaceOffset + halfExtent - .0001f)
                return CorridorGuard.Clear;

            if (!corridorRejectionLogged)
            {
                corridorRejectionLogged = true;
                Debug.LogWarning(
                    $"AFAREET_Q1_CLUTTER_REJECTED variant={variant + 1} " +
                    $"centrelineDistance={nearest:0.00} required=" +
                    $"{GuardrailInnerFaceOffset + halfExtent:0.00} guardrailFace={GuardrailInnerFaceOffset:0.0}");
            }
            return CorridorGuard.Rejected;
        }

        /// <summary>Centreline waypoints created by CairoTrackBuilder
        /// ("Waypoint 00".."Waypoint NN", the naming other runtime passes
        /// already depend on). Cached; rescanned if a scene reload destroyed
        /// the cached transforms.</summary>
        private static Transform[] ResolveWaypoints()
        {
            if (cachedWaypoints != null)
            {
                var alive = cachedWaypoints.Length >= 3;
                for (var i = 0; alive && i < cachedWaypoints.Length; i++)
                    alive = cachedWaypoints[i] != null;
                if (alive) return cachedWaypoints;
                cachedWaypoints = null;
            }

            var found = new List<Transform>();
            for (var i = 0; i < 256; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) break;
                found.Add(waypoint.transform);
            }
            if (found.Count < 3) return null;
            cachedWaypoints = found.ToArray();
            return cachedWaypoints;
        }

        /// <summary>Decoration is non-collidable behind the guardrail:
        /// disable immediately, then destroy any importer-generated collider
        /// so no crate/planter/table can ever stop or deflect the car.</summary>
        private static void StripImportedColliders(GameObject instance)
        {
            if (instance == null) return;
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null) continue;
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }
        }

        private static Transform FindFrontFacade(Transform buildingRoot)
        {
            foreach (var child in buildingRoot.GetComponentsInChildren<Transform>(true))
            {
                if (child != null && child.name.StartsWith("Facade Front V", StringComparison.Ordinal))
                    return child;
            }
            return null;
        }

        private static Vector3 PrimaryPosition(int variant, float width, float frontZ)
        {
            switch (variant)
            {
                case 0:
                    return new Vector3(width * .30f, 0f, frontZ - .72f);
                case 1:
                    return new Vector3(width * .27f, 0f, frontZ - .70f);
                default:
                    return new Vector3(0f, 0f, frontZ - 1.05f);
            }
        }

        private static Quaternion PrimaryRotation(int variant)
        {
            return variant == 2
                ? Quaternion.Euler(0f, 90f, 0f)
                : Quaternion.Euler(0f, 180f, 0f);
        }

        private static int StableVariantIndex(Vector3 position, float width, int count, int salt)
        {
            if (count <= 1) return 0;
            unchecked
            {
                var x = Mathf.RoundToInt(position.x * 2f);
                var z = Mathf.RoundToInt(position.z * 2f);
                var w = Mathf.RoundToInt(width * 10f);
                var hash = (x * 73856093) ^ (z * 19349663) ^ (w * 83492791) ^ salt;
                return (hash & int.MaxValue) % count;
            }
        }

        private static void Missing(string path)
        {
            if (!MissingLogged.Add(path)) return;
            Debug.LogError($"AFAREET_UART005_ROADSIDE_CLUTTER_RESOURCE_MISSING path={path}");
        }
    }
}
