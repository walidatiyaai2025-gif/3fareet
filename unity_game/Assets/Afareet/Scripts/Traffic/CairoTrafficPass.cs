using System;
using System.Collections.Generic;
using Afareet.World;
using UnityEngine;

namespace Afareet.Traffic
{
    /// <summary>
    /// Self-installing ambient traffic + parked scale-cue layer (U3D-TRF-001/002).
    /// Finds the authored route waypoints after track generation, parks original
    /// procedural cars beyond the rail line, and runs a fixed pool of ambient
    /// cars in the outer lanes with deterministic speeds, gap-keeping, player-
    /// relative recycling, and distance-tier update cadence. Ambient cars are
    /// visual only (no colliders, no real lights, emissive lamps) and never
    /// enter race ranking/checkpoints — rivals remain the race system's job.
    /// </summary>
    public sealed class CairoTrafficPass : MonoBehaviour
    {
        private const float ScanIntervalSeconds = .75f;
        private const float PlayerArcRefreshSeconds = .25f;
        private const float RouteCheckIntervalSeconds = 2f;

        // G95 glossy street palette: saturated clearcoat paint that
        // reads at night (was muted/dusty = slab). Taxi stays white.
        private static readonly Color[] PaintPalette =
        {
            new(.78f, .80f, .86f), // silver
            new(.92f, .86f, .68f), // champagne
            new(.08f, .16f, .48f), // deep glossy blue
            new(.72f, .08f, .12f), // glossy red
            new(.05f, .38f, .78f), // vivid blue
            new(.92f, .92f, .94f), // taxi white
            new(.85f, .55f, .14f), // amber sand
            new(.06f, .48f, .30f)  // glossy green
        };

        private readonly List<Vector3> routePoints = new();
        private readonly List<Vector3> routeForwards = new();
        private readonly List<float> routeArc = new();
        private readonly List<TrafficCar> traffic = new();
        private readonly List<ParkedCar> parked = new();
        private float routeLength;
        private float playerArc;
        private Transform player;
        private float nextScanAt;
        private float nextPlayerArcAt;
        private int frame;
        private bool built;
        private string builtRouteSignature;

        private static CairoTrafficPass instance;

        /// <summary>
        /// Stage TrafficDensity for the current race, set by bootstrap
        /// before/at stage build. Read every frame, so a late set (pass
        /// built before bootstrap ran) still takes effect immediately:
        /// slots beyond the active count hide and stop moving.
        /// </summary>
        public static float DensityScale { get; set; } = 1f;

        /// <summary>
        /// Stage switch: drop the built route/cars so the pass re-collects
        /// the new stage's waypoints on its next scan. Bootstrap calls
        /// this during teardown; the route-signature check in Update is
        /// the safety net if a stage is swapped without notice.
        /// </summary>
        public static void NotifyStageChanged()
        {
            if (instance != null)
                instance.Teardown();
        }

        private sealed class TrafficCar
        {
            public int Slot;
            public int Variant;
            public int LodIndex = 1;
            public Transform Root;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public float Arc;
            public float CruiseSpeed;
            public float PendingDelta;
        }

        private sealed class ParkedCar
        {
            public int Variant;
            public int LodIndex = 1;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Vector3 Position;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<CairoTrafficPass>() != null) return;
            var host = new GameObject("AFAREET U3D-TRF TRAFFIC PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoTrafficPass>();
        }

        private void Awake()
        {
            instance = this;
            nextScanAt = Time.unscaledTime + ScanIntervalSeconds;
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        private void Update()
        {
            frame++;
            if (!built)
            {
                if (Time.unscaledTime < nextScanAt) return;
                nextScanAt = Time.unscaledTime + ScanIntervalSeconds;
                TryBuild();
                return;
            }

            // Stage swapped under us (new waypoint route): rebuild rather
            // than drive the old stage's streets forever.
            if (Time.unscaledTime >= nextScanAt)
            {
                nextScanAt = Time.unscaledTime + RouteCheckIntervalSeconds;
                if (CurrentRouteSignature() != builtRouteSignature)
                {
                    Teardown();
                    return;
                }
            }

            if (player == null) FindPlayer();
            if (player != null && Time.unscaledTime >= nextPlayerArcAt)
            {
                nextPlayerArcAt = Time.unscaledTime + PlayerArcRefreshSeconds;
                playerArc = NearestArc(player.position);
            }

            UpdateTraffic(Time.deltaTime);
            UpdateParkedVisibility();
        }

        private void TryBuild()
        {
            if (!CairoTrafficPolicy.ValidateContract(out var reason))
            {
                Debug.LogError($"AFAREET_U3D_TRF001_POLICY_INVALID reason={reason}");
                enabled = false;
                return;
            }
            if (!TryCollectRoute()) return;

            FindPlayer();
            if (player != null) playerArc = NearestArc(player.position);
            try
            {
                BuildParked();
                BuildTrafficPool();
            }
            catch (System.Exception exception)
            {
                // Fail closed: retrying would append duplicate cars.
                Debug.LogError(
                    $"AFAREET_U3D_TRF001_BUILD_FAILED reason={exception.GetType().Name} verified=false");
                enabled = false;
                return;
            }
            built = true;
            builtRouteSignature = RouteSignature(routePoints);
            Debug.Log(
                $"AFAREET_U3D_TRF001_TRAFFIC_ACTIVE parked={parked.Count} pool={traffic.Count} " +
                $"active={CairoTrafficPolicy.ActiveTrafficCount(DensityScale)} " +
                $"routeLength={routeLength:F1} colliders=none lights=emissive-only verified=false");
        }

        private void Teardown()
        {
            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            traffic.Clear();
            parked.Clear();
            routePoints.Clear();
            routeForwards.Clear();
            routeArc.Clear();
            routeLength = 0f;
            player = null;
            built = false;
            builtRouteSignature = null;
            nextScanAt = Time.unscaledTime + ScanIntervalSeconds;
        }

        private static string RouteSignature(IReadOnlyList<Vector3> points)
        {
            if (points == null || points.Count == 0)
                return "none";
            var first = points[0];
            var middle = points[points.Count / 2];
            var last = points[points.Count - 1];
            return $"{points.Count}:{first.x:F1},{first.z:F1}:" +
                   $"{middle.x:F1},{middle.z:F1}:{last.x:F1},{last.z:F1}";
        }

        private string CurrentRouteSignature()
        {
            var found = new SortedDictionary<int, Transform>();
            foreach (var candidate in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (candidate == null ||
                    !candidate.name.StartsWith("Waypoint ", StringComparison.Ordinal))
                    continue;
                if (int.TryParse(candidate.name.Substring("Waypoint ".Length), out var index))
                    found[index] = candidate;
            }
            if (found.Count < 8)
                return "none";
            var points = new List<Vector3>(found.Count);
            foreach (var pair in found)
                points.Add(pair.Value.position);
            return RouteSignature(points);
        }

        private bool TryCollectRoute()
        {
            var found = new SortedDictionary<int, Transform>();
            foreach (var candidate in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (candidate == null ||
                    !candidate.name.StartsWith("Waypoint ", StringComparison.Ordinal))
                    continue;
                if (int.TryParse(candidate.name.Substring("Waypoint ".Length), out var index))
                    found[index] = candidate;
            }
            if (found.Count < 8) return false;

            routePoints.Clear();
            routeForwards.Clear();
            routeArc.Clear();
            foreach (var pair in found)
            {
                routePoints.Add(pair.Value.position);
                var forward = pair.Value.forward;
                forward.y = 0f;
                routeForwards.Add(forward.sqrMagnitude > .0001f ? forward.normalized : Vector3.forward);
            }
            routeLength = 0f;
            for (var i = 0; i < routePoints.Count; i++)
            {
                routeArc.Add(routeLength);
                routeLength += Vector3.Distance(
                    routePoints[i], routePoints[(i + 1) % routePoints.Count]);
            }
            return routeLength > 1f;
        }

        private void FindPlayer()
        {
            foreach (var candidate in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (candidate != null &&
                    candidate.name.StartsWith("PLAYER HERO", StringComparison.Ordinal))
                {
                    player = candidate;
                    return;
                }
            }
        }

        private void BuildParked()
        {
            for (var i = 0; i < CairoTrafficPolicy.ParkedCarCount; i++)
            {
                var arc = CairoTrafficPolicy.ParkedArcForIndex(i, routeLength);
                var lateral = CairoTrafficPolicy.ParkedLateralForIndex(i);
                var variant = CairoTrafficPolicy.ParkedVariantForIndex(i);
                var car = CreateCarObject(
                    $"AFAREET PARKED {i:00}", variant, PaintFor(i, variant));
                SampleRoute(arc, out var position, out var forward);
                var right = Vector3.Cross(Vector3.up, forward).normalized;
                // Nose along the street, alternating facing by side like real parking.
                var facing = lateral > 0f ? forward : -forward;
                car.transform.SetPositionAndRotation(
                    position + right * lateral +
                    Vector3.up * CairoTrafficPolicy.ParkedGroundOffsetFromWaypoint,
                    Quaternion.LookRotation(facing, Vector3.up));
                parked.Add(new ParkedCar
                {
                    Variant = variant,
                    Filter = car.GetComponent<MeshFilter>(),
                    Renderer = car.GetComponent<MeshRenderer>(),
                    Position = car.transform.position
                });
            }
        }

        private void BuildTrafficPool()
        {
            for (var slot = 0; slot < CairoTrafficPolicy.MaxTrafficPoolSize; slot++)
            {
                var variant = CairoTrafficPolicy.VariantForSlot(slot);
                var car = CreateCarObject(
                    $"AFAREET TRAFFIC {slot:00}", variant, PaintFor(slot + 31, variant));
                var entry = new TrafficCar
                {
                    Slot = slot,
                    Variant = variant,
                    Root = car.transform,
                    Filter = car.GetComponent<MeshFilter>(),
                    Renderer = car.GetComponent<MeshRenderer>(),
                    Arc = CairoTrafficPolicy.InitialArcForSlot(slot, routeLength),
                    CruiseSpeed = CairoTrafficPolicy.CruiseSpeedForSlot(slot)
                };
                traffic.Add(entry);
                PlaceTrafficCar(entry);
            }
        }

        private GameObject CreateCarObject(string name, int variant, Color paint)
        {
            var car = new GameObject(name);
            car.transform.SetParent(transform, false);
            car.AddComponent<MeshFilter>().sharedMesh =
                TrafficVehicleMeshBuilder.MeshForVariant(variant);
            var renderer = car.AddComponent<MeshRenderer>();
            // Hero material language, shared/cached instances only:
            // clearcoat paint, dark trim, tinted glass, emissive
            // light bars, bright trim, metal rim. No emissive trim
            // slot — that was the yellow star-wheel bug.
            renderer.sharedMaterials = new[]
            {
                MaterialLibrary.CarPaintVertexColor(paint, .10f),
                MaterialLibrary.CarDarkTrim(),
                MaterialLibrary.CarGlassTinted(),
                MaterialLibrary.CarHeadlight(),
                MaterialLibrary.CarTaillight(),
                MaterialLibrary.CarBrightTrim(),
                MaterialLibrary.CarRim(false)
            };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return car;
        }

        /// <summary>Swap to the distance LOD's shared mesh, only on
        /// change (no per-frame allocation; meshes are cached).</summary>
        private static void ApplyLod(
            MeshFilter filter, int variant, float distance, ref int lodIndex)
        {
            var lod = CairoTrafficPolicy.LodIndexForDistance(distance);
            if (lod == lodIndex || filter == null) return;
            lodIndex = lod;
            filter.sharedMesh = TrafficVehicleMeshBuilder.MeshForVariant(
                variant, (TrafficVehicleMeshBuilder.TrafficLod)lod);
        }

        private static Color PaintFor(int seed, int variant)
        {
            // The fictional taxi variant always wears white; others draw from the palette.
            if (variant == 2) return PaintPalette[5];
            var index = Mathf.Clamp(
                Mathf.FloorToInt(CairoTrafficPolicy.Hash01(seed, 71) * PaintPalette.Length),
                0, PaintPalette.Length - 1);
            return PaintPalette[index];
        }

        private void UpdateTraffic(float deltaTime)
        {
            var activeCount = CairoTrafficPolicy.ActiveTrafficCount(DensityScale);
            foreach (var car in traffic)
            {
                if (car.Slot >= activeCount)
                {
                    // Beyond this stage's density: parked out of sight.
                    car.Renderer.enabled = false;
                    car.PendingDelta = 0f;
                    continue;
                }
                var distance = player != null
                    ? Vector3.Distance(player.position, car.Root.position)
                    : 0f;
                var tier = CairoTrafficPolicy.TierForDistance(distance);
                car.Renderer.enabled = tier != TrafficDistanceTier.Hidden;
                ApplyLod(car.Filter, car.Variant, distance, ref car.LodIndex);
                car.PendingDelta += deltaTime;
                if (frame % CairoTrafficPolicy.UpdateCadence(tier) != car.Slot %
                    CairoTrafficPolicy.UpdateCadence(tier))
                    continue;

                var step = car.PendingDelta;
                car.PendingDelta = 0f;
                if (player != null &&
                    CairoTrafficPolicy.TryRespawnArc(
                        car.Arc, playerArc, car.Slot, routeLength, out var respawnArc))
                    car.Arc = respawnArc;

                var speed = car.CruiseSpeed;
                if (TryLeader(car, activeCount, out var leaderSpeed, out var gap))
                    speed = CairoTrafficPolicy.FollowSpeed(car.CruiseSpeed, leaderSpeed, gap);
                car.Arc = CairoTrafficPolicy.WrapArc(car.Arc + speed * step, routeLength);
                PlaceTrafficCar(car);
            }
        }

        private bool TryLeader(TrafficCar car, int activeCount, out float leaderSpeed, out float gap)
        {
            leaderSpeed = 0f;
            gap = float.MaxValue;
            var lane = CairoTrafficPolicy.LaneLateralForSlot(car.Slot);
            foreach (var other in traffic)
            {
                if (other == car || other.Slot >= activeCount ||
                    !Mathf.Approximately(CairoTrafficPolicy.LaneLateralForSlot(other.Slot), lane))
                    continue;
                var delta = CairoTrafficPolicy.SignedArcDelta(car.Arc, other.Arc, routeLength);
                if (delta > 0f && delta < gap)
                {
                    gap = delta;
                    leaderSpeed = other.CruiseSpeed;
                }
            }
            return gap < float.MaxValue;
        }

        private void PlaceTrafficCar(TrafficCar car)
        {
            SampleRoute(car.Arc, out var position, out var forward);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            car.Root.SetPositionAndRotation(
                position + right * CairoTrafficPolicy.LaneLateralForSlot(car.Slot) +
                Vector3.up * CairoTrafficPolicy.TrafficGroundOffsetFromWaypoint,
                Quaternion.LookRotation(forward, Vector3.up));
        }

        private void UpdateParkedVisibility()
        {
            if (player == null || frame % 6 != 0) return;
            foreach (var car in parked)
            {
                var distance = Vector3.Distance(player.position, car.Position);
                car.Renderer.enabled =
                    CairoTrafficPolicy.TierForDistance(distance) !=
                    TrafficDistanceTier.Hidden;
                ApplyLod(car.Filter, car.Variant, distance, ref car.LodIndex);
            }
        }

        private void SampleRoute(float arc, out Vector3 position, out Vector3 forward)
        {
            arc = CairoTrafficPolicy.WrapArc(arc, routeLength);
            var segment = routePoints.Count - 1;
            for (var i = 0; i < routePoints.Count; i++)
            {
                var nextArc = i + 1 < routePoints.Count ? routeArc[i + 1] : routeLength;
                if (arc >= routeArc[i] && arc < nextArc)
                {
                    segment = i;
                    break;
                }
            }
            var next = (segment + 1) % routePoints.Count;
            var segmentLength = Mathf.Max(
                .001f, Vector3.Distance(routePoints[segment], routePoints[next]));
            var t = Mathf.Clamp01((arc - routeArc[segment]) / segmentLength);
            position = Vector3.Lerp(routePoints[segment], routePoints[next], t);
            forward = Vector3.Slerp(routeForwards[segment], routeForwards[next], t);
            forward.y = 0f;
            forward = forward.sqrMagnitude > .0001f ? forward.normalized : Vector3.forward;
        }

        private float NearestArc(Vector3 worldPosition)
        {
            var bestArc = 0f;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < routePoints.Count; i++)
            {
                var next = (i + 1) % routePoints.Count;
                var a = routePoints[i];
                var ab = routePoints[next] - a;
                var t = ab.sqrMagnitude > .0001f
                    ? Mathf.Clamp01(Vector3.Dot(worldPosition - a, ab) / ab.sqrMagnitude)
                    : 0f;
                var distance = Vector3.Distance(worldPosition, a + ab * t);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestArc = routeArc[i] + ab.magnitude * t;
                }
            }
            return CairoTrafficPolicy.WrapArc(bestArc, routeLength);
        }
    }
}
