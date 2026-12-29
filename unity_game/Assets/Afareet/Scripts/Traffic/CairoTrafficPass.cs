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

        private static readonly Color[] PaintPalette =
        {
            new(.72f, .74f, .78f), // silver
            new(.85f, .82f, .72f), // faded beige
            new(.10f, .12f, .20f), // near-black blue
            new(.45f, .10f, .10f), // worn red
            new(.12f, .28f, .42f), // dusty blue
            new(.80f, .80f, .80f), // taxi white
            new(.55f, .42f, .20f), // sand
            new(.16f, .34f, .24f)  // deep green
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

        private sealed class TrafficCar
        {
            public int Slot;
            public Transform Root;
            public MeshRenderer Renderer;
            public float Arc;
            public float CruiseSpeed;
            public float PendingDelta;
        }

        private sealed class ParkedCar
        {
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

        private void Awake() => nextScanAt = Time.unscaledTime + ScanIntervalSeconds;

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
            Debug.Log(
                $"AFAREET_U3D_TRF001_TRAFFIC_ACTIVE parked={parked.Count} pool={traffic.Count} " +
                $"routeLength={routeLength:F1} colliders=none lights=emissive-only verified=false");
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
                    Renderer = car.GetComponent<MeshRenderer>(),
                    Position = car.transform.position
                });
            }
        }

        private void BuildTrafficPool()
        {
            for (var slot = 0; slot < CairoTrafficPolicy.TrafficPoolSize; slot++)
            {
                var variant = CairoTrafficPolicy.VariantForSlot(slot);
                var car = CreateCarObject(
                    $"AFAREET TRAFFIC {slot:00}", variant, PaintFor(slot + 31, variant));
                var entry = new TrafficCar
                {
                    Slot = slot,
                    Root = car.transform,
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
            renderer.sharedMaterials = new[]
            {
                // Slight emission keeps muted street paint readable at
                // night without turning traffic into neon rivals.
                RuntimeMaterials.Lit(paint, .3f, .7f, .12f),
                RuntimeMaterials.Lit(new Color(.05f, .09f, .15f), .6f, .85f, .3f),
                RuntimeMaterials.Lit(new Color(1f, .82f, .5f), .1f, .8f, 2.6f),
                RuntimeMaterials.Lit(new Color(.9f, .08f, .06f), .1f, .8f, 2.2f),
                RuntimeMaterials.Lit(new Color(1f, .62f, .12f), .1f, .8f, 1.8f)
            };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return car;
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
            foreach (var car in traffic)
            {
                var distance = player != null
                    ? Vector3.Distance(player.position, car.Root.position)
                    : 0f;
                var tier = CairoTrafficPolicy.TierForDistance(distance);
                car.Renderer.enabled = tier != TrafficDistanceTier.Hidden;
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
                if (TryLeader(car, out var leaderSpeed, out var gap))
                    speed = CairoTrafficPolicy.FollowSpeed(car.CruiseSpeed, leaderSpeed, gap);
                car.Arc = CairoTrafficPolicy.WrapArc(car.Arc + speed * step, routeLength);
                PlaceTrafficCar(car);
            }
        }

        private bool TryLeader(TrafficCar car, out float leaderSpeed, out float gap)
        {
            leaderSpeed = 0f;
            gap = float.MaxValue;
            var lane = CairoTrafficPolicy.LaneLateralForSlot(car.Slot);
            foreach (var other in traffic)
            {
                if (other == car ||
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
                car.Renderer.enabled =
                    CairoTrafficPolicy.TierForDistance(
                        Vector3.Distance(player.position, car.Position)) !=
                    TrafficDistanceTier.Hidden;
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
