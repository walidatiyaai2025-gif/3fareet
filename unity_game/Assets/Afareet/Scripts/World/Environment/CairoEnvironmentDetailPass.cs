using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Afareet.World.Environment
{
    /// <summary>
    /// AAA environment detail pass: an additive dressing layer applied per
    /// stage on top of whatever the stage builder produced — facade street
    /// wall with lit-window patterns/AC/balconies/awnings/rooftop props,
    /// original Arabic neon signage, street props with lamp glow pools,
    /// palms/trees/planters, ground wear, sky dome with stars/moon/clouds
    /// matched to each stage's time of day, and two distant skyline layers.
    ///
    /// Integration contract (deliberately zero-touch for other owners):
    ///  - No stage builder, shader, material, car, VFX, audio or quality
    ///    file is edited. This pass self-installs like the existing
    ///    roadside passes and discovers the route from "Waypoint NN"
    ///    objects, the established cross-pass contract.
    ///  - Unlike the older one-shot passes it detects route identity
    ///    changes (stage switch tears the old track down) and rebuilds,
    ///    destroying its previous root — no stale dressing from the last
    ///    stage, no duplicates.
    ///  - Stage id is read by reflection from StageCareerStore (World
    ///    assembly must not reference CareerRuntime); if that ever fails it
    ///    falls back to a route-signature inference, then Cairo Night.
    ///  - Everything is merged into material batches (see
    ///    EnvironmentDetailPolicy for budgets); the only per-frame work is
    ///    a 2 Hz distance-tier check on the vegetation/ground halves.
    ///  - No colliders are created; placement is clearance-checked against
    ///    every route segment so dressing can never intrude on the road,
    ///    including where hairpins fold the route back on itself.
    /// </summary>
    public sealed class CairoEnvironmentDetailPass : MonoBehaviour
    {
        private const string RootName = "3FAREET ENVIRONMENT DETAIL";
        private const float PollInterval = 0.4f;

        private GameObject builtRoot;
        private int builtSignature;
        private int pendingSignature;
        private int pendingStablePolls;
        private float pollTimer;
        private float tierTimer;
        private readonly List<(Transform Chunk, Vector3 Centre)> culledChunks =
            new List<(Transform, Vector3)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (GameObject.Find("3FAREET ENVIRONMENT DETAIL PASS") != null) return;
            var host = new GameObject("3FAREET ENVIRONMENT DETAIL PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoEnvironmentDetailPass>();
        }

        private void Update()
        {
            pollTimer -= Time.deltaTime;
            if (pollTimer <= 0f)
            {
                pollTimer = PollInterval;
                PollRoute();
            }
            tierTimer -= Time.deltaTime;
            if (tierTimer <= 0f)
            {
                tierTimer = 0.5f;
                ApplyDistanceTiers();
            }
        }

        private void PollRoute()
        {
            var route = CollectRoute();
            if (route == null || route.Length < 8)
            {
                pendingSignature = 0;
                pendingStablePolls = 0;
                return;
            }
            var signature = RouteSignature(route);
            if (signature == builtSignature) return;
            // Require the same route on two consecutive polls so a stage
            // teardown/rebuild in flight never gets dressed half-built.
            if (signature != pendingSignature)
            {
                pendingSignature = signature;
                pendingStablePolls = 1;
                return;
            }
            if (++pendingStablePolls < 2) return;
            Rebuild(route, signature);
        }

        private static Vector3[] CollectRoute()
        {
            var points = new List<Vector3>(128);
            for (var i = 0; i < 160; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) break;
                points.Add(waypoint.transform.position);
            }
            return points.Count >= 8 ? points.ToArray() : null;
        }

        private static int RouteSignature(Vector3[] route)
        {
            unchecked
            {
                var hash = route.Length * 397;
                for (var i = 0; i < route.Length; i += 3)
                {
                    hash = hash * 31 + Mathf.RoundToInt(route[i].x * 2f);
                    hash = hash * 31 + Mathf.RoundToInt(route[i].y * 2f);
                    hash = hash * 31 + Mathf.RoundToInt(route[i].z * 2f);
                }
                return hash;
            }
        }

        private void Rebuild(Vector3[] route, int signature)
        {
            if (builtRoot != null) Destroy(builtRoot);
            culledChunks.Clear();

            var stageId = ResolveStageId(route);
            var profile = EnvironmentDetailPolicy.ProfileFor(stageId);
            var ctx = BuildContext(route, profile);

            builtRoot = new GameObject(RootName);
            builtRoot.transform.SetParent(transform, false);

            var drawCalls = 0;
            var triangles = 0;

            var facadeBatch = new EnvironmentMeshBatch();
            EnvironmentDetailBuilders.BuildFacades(ctx, facadeBatch);
            drawCalls += FlushChunk(facadeBatch, "Env Facades", out var facadeTris);
            triangles += facadeTris;

            var propsBatch = new EnvironmentMeshBatch();
            EnvironmentDetailBuilders.BuildStreetProps(ctx, propsBatch);
            drawCalls += FlushChunk(propsBatch, "Env Street Props", out var propsTris);
            triangles += propsTris;

            for (var half = 0; half < 2; half++)
            {
                var batch = new EnvironmentMeshBatch();
                EnvironmentDetailBuilders.BuildVegetationAndGround(ctx, batch, half);
                var chunk = new GameObject($"Env Vegetation Ground {half}");
                chunk.transform.SetParent(builtRoot.transform, false);
                drawCalls += batch.Flush(chunk.transform, $"Env VegGround{half}");
                triangles += batch.TriangleCount;
                culledChunks.Add((chunk.transform, HalfCentre(route, half)));
            }

            var skyBatch = new EnvironmentMeshBatch();
            EnvironmentDetailBuilders.BuildSkyAndSkyline(ctx, skyBatch);
            drawCalls += FlushChunk(skyBatch, "Env Sky Skyline", out var skyTris);
            triangles += skyTris;

            builtSignature = signature;
            Debug.Log(
                $"AFAREET_ENV_DETAIL_ACTIVE stage={profile.StageId} " +
                $"waypoints={route.Length} drawCalls={drawCalls} " +
                $"triangles={triangles} budgetDraws={EnvironmentDetailPolicy.MaxDrawCalls} " +
                $"budgetTris={EnvironmentDetailPolicy.MaxTriangles} verified=false");
            if (drawCalls > EnvironmentDetailPolicy.MaxDrawCalls ||
                triangles > EnvironmentDetailPolicy.MaxTriangles)
                Debug.LogWarning(
                    $"AFAREET_ENV_DETAIL_OVER_BUDGET stage={profile.StageId} " +
                    $"drawCalls={drawCalls} triangles={triangles} verified=false");
        }

        private int FlushChunk(EnvironmentMeshBatch batch, string name, out int triangles)
        {
            var chunk = new GameObject(name);
            chunk.transform.SetParent(builtRoot.transform, false);
            triangles = batch.TriangleCount;
            return batch.Flush(chunk.transform, name);
        }

        private static Vector3 HalfCentre(Vector3[] route, int half)
        {
            var start = half == 0 ? 0 : route.Length / 2;
            var end = half == 0 ? route.Length / 2 : route.Length;
            var sum = Vector3.zero;
            for (var i = start; i < end; i++) sum += route[i];
            return sum / Mathf.Max(1, end - start);
        }

        private void ApplyDistanceTiers()
        {
            if (culledChunks.Count == 0) return;
            var camera = Camera.main;
            if (camera == null) return;
            var cameraPos = camera.transform.position;
            foreach (var (chunk, centre) in culledChunks)
            {
                if (chunk == null) continue;
                var visible = Vector3.Distance(cameraPos, centre) <=
                              EnvironmentDetailPolicy.PropCullDistance;
                if (chunk.gameObject.activeSelf != visible)
                    chunk.gameObject.SetActive(visible);
            }
        }

        private static EnvironmentContext BuildContext(Vector3[] route,
            EnvironmentDetailPolicy.StageProfile profile)
        {
            var count = route.Length;
            var right = new Vector3[count];
            var forward = new Vector3[count];
            var centroid = Vector3.zero;
            for (var i = 0; i < count; i++) centroid += route[i];
            centroid /= count;
            centroid.y = 0f;

            var extent = 0f;
            for (var i = 0; i < count; i++)
            {
                var next = route[(i + 1) % count];
                var prev = route[(i - 1 + count) % count];
                var tangent = next - prev;
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
                forward[i] = tangent.normalized;
                right[i] = Vector3.Cross(Vector3.up, forward[i]).normalized;
                var flat = route[i];
                flat.y = 0f;
                extent = Mathf.Max(extent, Vector3.Distance(flat, centroid));
            }

            var seedBase = 0;
            foreach (var c in profile.StageId) seedBase = seedBase * 31 + c;

            return new EnvironmentContext
            {
                Profile = profile,
                Palette = new EnvironmentPalette(profile),
                Route = route,
                Right = right,
                Forward = forward,
                Centroid = centroid,
                RouteExtent = extent,
                SeedBase = seedBase
            };
        }

        // ---------------------------------------------------------------
        // Stage identification
        // ---------------------------------------------------------------

        private static string ResolveStageId(Vector3[] route)
        {
            var reflected = TryReadSelectedStageId();
            if (!string.IsNullOrEmpty(reflected)) return reflected;
            return InferStageId(route);
        }

        private static string TryReadSelectedStageId()
        {
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType(
                        "Afareet.CareerRuntime.StageCareerStore", false);
                    if (type == null) continue;
                    var selected = type.GetProperty("SelectedStage",
                        BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                    var id = selected?.GetType().GetProperty("Id",
                        BindingFlags.Public | BindingFlags.Instance)?.GetValue(selected)
                        as string;
                    if (!string.IsNullOrEmpty(id)) return id;
                }
            }
            catch
            {
                // Reflection is best-effort; signature inference covers us.
            }
            return null;
        }

        /// <summary>Fallback inference from route shape alone: waypoint
        /// counts (Downtown 66, Cairo/Nile 72, Giza/Ring 96), deck height
        /// (Ring Road is elevated), and Nile's long thin bounds.</summary>
        internal static string InferStageId(Vector3[] route)
        {
            if (route == null || route.Length == 0) return "cairo_night";
            var maxY = float.MinValue;
            var minX = float.MaxValue; var maxX = float.MinValue;
            var minZ = float.MaxValue; var maxZ = float.MinValue;
            foreach (var p in route)
            {
                maxY = Mathf.Max(maxY, p.y);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            if (maxY > 8f) return "ring_road";
            if (route.Length >= 90) return "giza";
            if (route.Length <= 68) return "downtown";
            var widthX = maxX - minX;
            var widthZ = maxZ - minZ;
            if (widthZ > widthX * 1.55f) return "nile_corniche";
            return "cairo_night";
        }
    }
}
