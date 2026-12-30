using System;
using System.Collections.Generic;
using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using Afareet.Rendering.NeonNight;
using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    [Flags]
    public enum NeonDensityFeatures
    {
        None = 0, Storefronts = 1, Billboards = 2, Props = 4,
        ParkedCars = 8, Structures = 16, Rain = 32,
        All = Storefronts | Billboards | Props | ParkedCars | Structures | Rain
    }

    public readonly struct NeonDensityResult
    {
        public NeonDensityResult(int chunks, int drawCalls, int instanced,
            int storefronts, int billboards, int parkedCars, int props,
            NeonWeather weather)
        {
            Chunks = chunks; DrawCalls = drawCalls; Instanced = instanced;
            Storefronts = storefronts; Billboards = billboards;
            ParkedCars = parkedCars; Props = props; Weather = weather;
        }
        public int Chunks { get; }
        public int DrawCalls { get; }
        public int Instanced { get; }
        public int Storefronts { get; }
        public int Billboards { get; }
        public int ParkedCars { get; }
        public int Props { get; }
        public NeonWeather Weather { get; }
        public static NeonDensityResult Empty(NeonWeather weather) =>
            new NeonDensityResult(0, 0, 0, 0, 0, 0, 0, weather);
    }

    /// <summary>
    /// MERGE POINT for stage builders (the only call integration needs):
    ///
    ///   NeonDensityRegistry.BuildAlongRoute(
    ///       parent, stageId, centrelinePoints, roadHalfWidth,
    ///       closedLoop: true, seed: 7);
    ///
    /// or register during build and build later:
    ///   NeonDensityRegistry.Register(stageId, parent, points, halfWidth, true, 7);
    ///   NeonDensityRegistry.BuildRegistered(stageId);
    ///
    /// Safe fallback: if a stage never registers (or registers an empty
    /// route), BuildRegistered logs once and returns Empty — the stage
    /// builds exactly as before, nothing spawns, nothing throws.
    /// Density, culling and rain all follow the quality-tier contract.
    /// </summary>
    public static class NeonDensityRegistry
    {
        private sealed class Registration
        {
            public Transform Parent; public Vector3[] Points;
            public float RoadHalfWidth; public bool ClosedLoop; public int Seed;
            public NeonDensityFeatures Features;
        }

        private static readonly Dictionary<string, Registration> Pending =
            new Dictionary<string, Registration>();
        private static readonly HashSet<string> Warned = new HashSet<string>();

        public static void Register(string stageId, Transform parent,
            IReadOnlyList<Vector3> centreline, float roadHalfWidth,
            bool closedLoop, int seed = 7,
            NeonDensityFeatures features = NeonDensityFeatures.All)
        {
            if (string.IsNullOrEmpty(stageId) || centreline == null ||
                centreline.Count < 2) return;
            var points = new Vector3[centreline.Count];
            for (int i = 0; i < points.Length; i++) points[i] = centreline[i];
            Pending[stageId] = new Registration
            {
                Parent = parent, Points = points, RoadHalfWidth = roadHalfWidth,
                ClosedLoop = closedLoop, Seed = seed, Features = features
            };
        }

        public static bool IsRegistered(string stageId) =>
            stageId != null && Pending.ContainsKey(stageId);

        public static NeonDensityResult BuildRegistered(string stageId)
        {
            if (stageId == null || !Pending.TryGetValue(stageId, out var reg))
            {
                if (stageId != null && Warned.Add(stageId))
                    Debug.Log($"[NeonDensity] stage '{stageId}' not registered; " +
                              "density layer skipped (safe fallback).");
                return NeonDensityResult.Empty(
                    NeonDensityPolicy.WeatherForStage(stageId));
            }
            Pending.Remove(stageId);
            return BuildAlongRoute(reg.Parent, stageId, reg.Points,
                reg.RoadHalfWidth, reg.ClosedLoop, reg.Seed, reg.Features);
        }

        public static NeonDensityResult BuildAlongRoute(Transform parent,
            string stageId, IReadOnlyList<Vector3> centreline,
            float roadHalfWidth, bool closedLoop, int seed = 7,
            NeonDensityFeatures features = NeonDensityFeatures.All)
        {
            var weather = NeonDensityPolicy.WeatherForStage(stageId);
            if (centreline == null || centreline.Count < 2 || roadHalfWidth <= 0f)
                return NeonDensityResult.Empty(weather);
            // Signage density single-sourced from the neon-night
            // stage table (tier-scaled in NeonNightPolicy.For).
            var budget = NeonDensityPolicy.CurrentBudget(
                NeonNightBootstrap.Current.SignDensityPer100m);
            NeonDensityContext.Wetness01 = NeonDensityPolicy.Wetness01(weather);
            var route = new RouteSampler(centreline, closedLoop);
            if (route.Length < 20f) return NeonDensityResult.Empty(weather);

            var root = new GameObject($"NeonDensity {stageId}");
            if (parent != null) root.transform.SetParent(parent, false);
            int chunkCount = NeonDensityPolicy.ChunkCount(route.Length, budget);
            float chunkLength = route.Length / chunkCount;
            var batches = new EnvironmentMeshBatch[chunkCount];
            var centres = new Vector3[chunkCount];
            for (int i = 0; i < chunkCount; i++)
            {
                batches[i] = new EnvironmentMeshBatch();
                centres[i] = route.SampleAt((i + .5f) * chunkLength).Position;
            }
            EnvironmentMeshBatch BatchAt(float arc) =>
                batches[Mathf.Clamp((int)(arc / chunkLength), 0, chunkCount - 1)];

            var collector = new InstancedPropCollector(stageId);
            int storefronts = 0, billboards = 0, parked = 0, props = 0;
            float half = roadHalfWidth;

            // ---- storefronts both sides, staggered ----
            if ((features & NeonDensityFeatures.Storefronts) != 0)
            {
                int index = 0;
                for (float arc = 0f; arc < route.Length; arc += budget.StorefrontSpacing)
                foreach (float side in new[] { 1f, -1f })
                {
                    float a = arc + (side > 0f ? 0f : budget.StorefrontSpacing * .5f);
                    if (a >= route.Length) continue;
                    if (!NeonDensityPolicy.Keep(seed, index, .97f, 71)) { index++; continue; }
                    var s = route.SampleAt(a);
                    // Varied setback so the street wall steps in/out
                    // instead of one flat slab line.
                    float setback = 4.1f + 1.1f *
                        NeonDensityPolicy.Hash01(seed, index, 78);
                    var frame = SideFrame(s, side, half + setback);
                    NeonStorefrontBuilder.Build(BatchAt(a), frame, seed, index,
                        budget.InteriorDetail);
                    storefronts++; index++;
                }
            }

            // ---- street props ----
            if ((features & NeonDensityFeatures.Props) != 0)
            {
                int index = 0;
                Vector3[] lastAnchors = null; float lastPoleArc = -999f;
                for (float arc = 6f; arc < route.Length; arc += 11f, index++)
                {
                    var s = route.SampleAt(arc);
                    float side = index % 2 == 0 ? 1f : -1f;
                    if (NeonDensityPolicy.Keep(seed, index, budget.PropKeep01, 72))
                    {
                        // Lamp every ~22m (alternate slots), else small prop.
                        if (index % 2 == 0)
                        {
                            NeonStreetProps.Lamp(BatchAt(arc), collector,
                                SideFrame(s, side, half + 1.1f),
                                budget.Tier >= MobileRenderTier.High);
                            props++;
                        }
                        else
                        {
                            var f = SideFrame(s, side, half + 1.5f);
                            float roll = NeonDensityPolicy.Hash01(seed, index, 73);
                            if (roll < .22f) NeonStreetProps.Bin(BatchAt(arc), collector, f, seed, index);
                            else if (roll < .4f) NeonStreetProps.Hydrant(BatchAt(arc), collector, f);
                            else if (roll < .58f) NeonStreetProps.Barrier(BatchAt(arc), collector, f);
                            else if (roll < .76f)
                            {
                                NeonStreetProps.Cone(BatchAt(arc), collector,
                                    SideFrame(s, side, half + .55f));
                                NeonStreetProps.Cone(BatchAt(arc), collector,
                                    SideFrame(route.SampleAt(arc + 2.2f), side, half + .55f));
                            }
                            else if (roll < .88f) NeonStreetProps.BusStop(BatchAt(arc), collector, f, seed, index);
                            else NeonStreetProps.TrafficLight(BatchAt(arc), collector, f,
                                NeonDensityPolicy.Pick(seed, index, 3, 74));
                            props++;
                        }
                    }
                    // Power poles + lines on one side.
                    if (budget.PowerLines && arc - lastPoleArc >= 38f)
                    {
                        lastPoleArc = arc;
                        var anchors = NeonStreetProps.PowerPole(BatchAt(arc), collector,
                            SideFrame(s, -1f, half + 3.4f));
                        if (lastAnchors != null)
                            for (int i = 0; i < anchors.Length; i++)
                                NeonStreetProps.PowerLine(BatchAt(arc),
                                    lastAnchors[i], anchors[i]);
                        lastAnchors = anchors; props++;
                    }
                }
            }

            // ---- parked rows (kerbside, both sides in stretches) ----
            if ((features & NeonDensityFeatures.ParkedCars) != 0)
            {
                int index = 0;
                float stretch = 55f;
                for (float arc = 10f; arc < route.Length; arc += stretch, index++)
                foreach (float side in new[] { 1f, -1f })
                {
                    if (!NeonDensityPolicy.Keep(seed, index * 2 + (side > 0f ? 0 : 1), .8f, 75))
                        continue;
                    var s = route.SampleAt(arc);
                    // Car forward = travel direction on its side of road.
                    var right = s.Tangent * side;
                    var forward = Vector3.Cross(right, Vector3.up);
                    var origin = s.Position + s.SideRight * (side * (half + 1.7f));
                    var frame = new NeonFrame(origin, right, forward);
                    int maxCars = Mathf.RoundToInt(
                        budget.ParkedPer100m * stretch / 100f);
                    float used = NeonParkedCars.BuildRow(BatchAt(arc), frame,
                        seed, index * 37 + (side > 0f ? 0 : 500), maxCars, stretch - 6f);
                    parked += Mathf.RoundToInt(used / (NeonParkedCars.CarLength + 1.5f));
                }
            }

            // ---- billboards + gantries/arches ----
            if ((features & NeonDensityFeatures.Billboards) != 0)
            {
                int index = 0;
                for (float arc = budget.BillboardEveryMeters * .6f;
                     arc < route.Length; arc += budget.BillboardEveryMeters, index++)
                {
                    var s = route.SampleAt(arc);
                    float side = index % 2 == 0 ? 1f : -1f;
                    var size = (NeonBillboardBuilder.Size)
                        NeonDensityPolicy.Pick(seed, index, 3, 76);
                    NeonBillboardBuilder.Build(BatchAt(arc),
                        SideFrame(s, side, half + 9.5f), seed, index, size,
                        6.5f + 2.5f * NeonDensityPolicy.Hash01(seed, index, 77));
                    billboards++;
                }
            }
            if ((features & NeonDensityFeatures.Structures) != 0)
            {
                int index = 0;
                for (float arc = budget.GantryEveryMeters * .5f;
                     arc < route.Length; arc += budget.GantryEveryMeters, index++)
                {
                    var s = route.SampleAt(arc);
                    var frame = new NeonFrame(s.Position, s.SideRight, s.Tangent);
                    if (index % 3 == 2)
                        NeonStructures.Arch(BatchAt(arc), frame, half, seed, index);
                    else
                        NeonStructures.Gantry(BatchAt(arc), frame, half, seed, index);
                    props++;
                }
            }

            // ---- flush chunks with distance culling ----
            int drawCalls = 0;
            for (int i = 0; i < chunkCount; i++)
            {
                var chunkGo = new GameObject($"NeonDensity Chunk {i:00}");
                chunkGo.transform.SetParent(root.transform, false);
                drawCalls += batches[i].Flush(chunkGo.transform, $"NeonDensity {i:00}");
                var culler = chunkGo.AddComponent<NeonDensityChunkCuller>();
                culler.Initialise(centres[i], chunkLength * .6f, i);
            }
            int instanced = collector.Flush();

            if ((features & NeonDensityFeatures.Rain) != 0 &&
                weather != NeonWeather.Dry)
            {
                var rain = NeonRain.Attach(root.transform, stageId);
                rain.SetGroundHeight(centreline[0].y);
            }

            var result = new NeonDensityResult(chunkCount, drawCalls, instanced,
                storefronts, billboards, parked, props, weather);
            Debug.Log($"[NeonDensity] {stageId}: chunks={chunkCount} " +
                      $"drawCalls={drawCalls} instanced={instanced} " +
                      $"shops={storefronts} billboards={billboards} " +
                      $"parked~{parked} props={props} weather={weather} " +
                      $"tier={budget.Tier}");
            return result;
        }

        private static NeonFrame SideFrame(RouteSampler.Sample s, float side,
            float offset)
        {
            var origin = s.Position + s.SideRight * (side * offset);
            var towardRoad = -s.SideRight * side;
            var right = Vector3.Cross(Vector3.up, towardRoad);
            return new NeonFrame(origin, right, towardRoad);
        }

        /// <summary>Arc-length sampler over the stage centreline.</summary>
        private sealed class RouteSampler
        {
            public readonly struct Sample
            {
                public Sample(Vector3 position, Vector3 tangent)
                {
                    Position = position; Tangent = tangent;
                    SideRight = Vector3.Cross(Vector3.up, tangent).normalized;
                }
                public Vector3 Position { get; }
                public Vector3 Tangent { get; }
                public Vector3 SideRight { get; }
            }

            private readonly Vector3[] points;
            private readonly float[] cumulative;
            private readonly bool closed;
            public float Length { get; }

            public RouteSampler(IReadOnlyList<Vector3> centreline, bool closedLoop)
            {
                closed = closedLoop;
                points = new Vector3[centreline.Count];
                for (int i = 0; i < points.Length; i++) points[i] = centreline[i];
                int segments = closed ? points.Length : points.Length - 1;
                cumulative = new float[segments + 1];
                for (int i = 0; i < segments; i++)
                    cumulative[i + 1] = cumulative[i] +
                        Vector3.Distance(points[i], points[(i + 1) % points.Length]);
                Length = cumulative[segments];
            }

            public Sample SampleAt(float arc)
            {
                if (Length <= 0f) return new Sample(points[0], Vector3.forward);
                arc = closed ? Mathf.Repeat(arc, Length)
                             : Mathf.Clamp(arc, 0f, Length - .001f);
                int seg = Array.BinarySearch(cumulative, arc);
                if (seg < 0) seg = ~seg - 1;
                seg = Mathf.Clamp(seg, 0, cumulative.Length - 2);
                float segLen = Mathf.Max(.001f, cumulative[seg + 1] - cumulative[seg]);
                float t = (arc - cumulative[seg]) / segLen;
                var a = points[seg];
                var b = points[(seg + 1) % points.Length];
                var tangent = (b - a);
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
                return new Sample(Vector3.Lerp(a, b, t), tangent.normalized);
            }
        }
    }

    /// <summary>Distance culling for one merged chunk: renderer toggle
    /// only, checked at 4Hz staggered by chunk index, radius from the
    /// tier budget (and live tier changes).</summary>
    public sealed class NeonDensityChunkCuller : MonoBehaviour
    {
        private Renderer[] renderers;
        private Vector3 centre;
        private float chunkRadius;
        private float nextCheck;
        private bool visible = true;

        public void Initialise(Vector3 chunkCentre, float radius, int index)
        {
            centre = chunkCentre; chunkRadius = radius;
            renderers = GetComponentsInChildren<Renderer>(true);
            nextCheck = Time.time + (index % 8) * .03f;
            Check();
        }

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + .25f;
            Check();
        }

        private void Check()
        {
            var cam = Camera.main;
            if (cam == null || renderers == null) return;
            float distance = Vector3.Distance(cam.transform.position, centre)
                             - chunkRadius;
            bool shouldShow = !NeonDensityPolicy.IsCulled(distance,
                NeonDensityPolicy.CurrentBudget());
            if (shouldShow == visible) return;
            visible = shouldShow;
            foreach (var r in renderers) if (r != null) r.enabled = visible;
        }
    }
}
