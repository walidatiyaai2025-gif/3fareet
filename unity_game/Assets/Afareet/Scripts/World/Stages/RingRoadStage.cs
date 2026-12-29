using System;
using System.Collections.Generic;
using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;

namespace Afareet.World.Stages
{
    /// <summary>
    /// الطريق الدائري (Ring Road, مدينة نصر) — stage 4, the longest/fastest
    /// circuit in 3Fareet. Fully original, authored procedural 3D: an elevated
    /// night highway deck on paired pillars, interchange overpasses crossing
    /// above the route, visual on/off ramps, concrete guardrails with metal
    /// top rails, overhead Arabic direction gantries, lit tower blocks,
    /// neon edge accents, long straights and banked sweepers.
    ///
    /// Assembly note: this file lives in Afareet.World, which deliberately has
    /// no reference to Afareet.Race / Afareet.Traffic (Race references World).
    /// It therefore exposes a <see cref="Definition"/> plus a built
    /// <see cref="TrackRuntime"/> and leaves checkpoint/AI/traffic wiring to
    /// the integrator (Worker 5). Exact registration lines are documented in
    /// the worker handoff and summarised on <see cref="Definition"/>.
    ///
    /// Performance contract: static build only — no Update, no per-frame
    /// allocations. All scenery is merged into one mesh per material batch
    /// (see <see cref="MaxSceneryDrawCalls"/>); the only colliders are the
    /// deck segments and guardrail runs the car can actually touch.
    /// </summary>
    public static class RingRoadStage
    {
        public const string StageId = "ring_road";
        public const string ArabicName = "الطريق الدائري";
        public const string DistrictArabicName = "مدينة نصر";
        public const int Difficulty = 4;

        // Route / deck geometry. Wider than the 14 m Cairo street circuit:
        // three highway lanes plus shoulders, elevated well above the city.
        public const int WaypointCount = 96;
        public const float RoadWidth = 18f; // Drivable asphalt only (Q1 standard).
        // Q1 corridor (NFS §2): 18 m drivable + 2.5 m non-collidable
        // shoulder each side, then the guardrail. The deck slab/collider
        // extends under the shoulder to the rail's outer face so a car on
        // the shoulder is supported, but nothing collidable stands in
        // |lateral| < GuardrailInnerLateral.
        public const float ShoulderWidth = 2.5f;
        public const float GuardrailInnerLateral = RoadWidth * .5f + ShoulderWidth; // 11.5
        public const float GuardrailThickness = .55f;
        public const float GuardrailCenterLateral =
            GuardrailInnerLateral + GuardrailThickness * .5f; // 11.775
        public const float GuardrailOuterLateral =
            GuardrailInnerLateral + GuardrailThickness; // 12.05
        public const float DeckWidth = GuardrailOuterLateral * 2f; // 24.1
        public const float GuardrailConcreteHeight = 1.15f;
        public const float GuardrailSteelHeight = .32f;
        public const float GuardrailHeight =
            GuardrailConcreteHeight + GuardrailSteelHeight; // 1.47, collider = visual
        // Every collidable/visual prop stands behind the guardrail.
        public const float GantryPostLateral = 12.6f;
        public const float StartPostLateral = 12.6f;
        public const float StreetLightLateral = 12.6f;
        public const float RampCenterLateral = 15.9f; // 6.5 m ramp: inner edge 12.65
        public const float ChevronLateral = 13.4f;
        // Support columns sit under the deck (outer edge 6.56 < 9 drivable
        // half-width, top below the deck surface, no collider).
        public const float SupportColumnLateral = RoadWidth * .32f; // 5.76
        public const float SupportColumnWidth = 1.6f;
        // Lowest overhead furniture: gantry sign panel bottom above deck.
        public const float GantrySignBottomHeight = 5f;
        public const float DeckThickness = 1.1f;
        public const float MinDeckHeight = 14f;
        public const float MaxBankDegrees = 7f;

        // Race shape handed to the integrator.
        public const int CheckpointCount = 12;
        public const int CheckpointStride = WaypointCount / CheckpointCount;
        public const int RivalCount = 7;
        public const float TrafficDensityMultiplier = 1.6f;
        public const int RecommendedTrafficPoolSize = 14; // Cairo street pool is 8.
        public const float TrafficLaneLateral = 4.7f;     // Matches CairoTrafficPolicy.
        public const float RecommendedCheckpointTriggerWidth = 17f;
        public const float RecommendedCheckpointTriggerHeight = 5f;
        public const float RecommendedCheckpointTriggerDepth = 4f;

        // Perf budgets (asserted in EditMode tests against the constants and
        // the deterministic route; triangle count is build-time reported).
        public const int MaxSceneryDrawCalls = 40;
        public const int MaxSceneryTriangles = 160000;
        public const int MaxDeckColliders = WaypointCount;
        // One collider per side per segment, exactly matching the visual
        // rail box. (The old 2-segment runs' faces reached |lateral| ~7.8 at
        // the tightest corner — inside the drivable surface.)
        public const int MaxGuardrailColliders = WaypointCount * 2;

        /// <summary>Original Arabic direction legends for the overhead gantries.</summary>
        public static readonly string[] GantryLegends =
        {
            "الطريق الدائري",
            "مدينة نصر ↑",
            "التجمع الخامس ←",
            "المطار →",
            "مصر الجديدة ↑",
            "المعادي ←",
            "مدينة نصر ↑",
            "الطريق الدائري",
        };

        /// <summary>
        /// Immutable stage definition for career/menu registration.
        /// Integrator registration (Worker 5, shared files — not edited here):
        ///   career node : new CareerRaceNode("ring_road_gp", RingRoadStage.ArabicName,
        ///                     CareerRaceMode.Circuit, RingRoadStage.StageId, requiredStars: 9,
        ///                     targetTimeSeconds: RingRoadStage.Definition.TargetTimeSeconds)
        ///   build       : var built = RingRoadStage.Build(parent);
        ///   checkpoints : RaceCheckpointRuntimeBuilder.Build(built.Track, parent,
        ///                     RingRoadStage.RecommendedCheckpointTriggerWidth,
        ///                     RingRoadStage.RecommendedCheckpointTriggerHeight,
        ///                     RingRoadStage.RecommendedCheckpointTriggerDepth);
        ///                 — or build only Definition.CheckpointWaypointIndices and
        ///                   Configure triggers 0..CheckpointCount-1 in order.
        ///   rivals      : rival.GetComponent&lt;AiRacer&gt;().Configure(built.Track.Waypoints, i);
        ///                 placed at built.GridPosition(i + 1), player at built.GridPosition(0).
        ///   traffic     : pool size Definition.RecommendedTrafficPoolSize at
        ///                 Definition.TrafficLaneLateral; gate CairoTrafficPass's
        ///                 parked-car layer off for this stage (no sidewalk slab
        ///                 exists on the elevated deck, parked cars would float).
        /// </summary>
        public static StageDefinition Definition { get; } = new StageDefinition(
            StageId, ArabicName, DistrictArabicName, Difficulty,
            WaypointCount, CheckpointCount, RivalCount,
            TrafficDensityMultiplier, RecommendedTrafficPoolSize,
            targetTimeSeconds: 150.0);

        public sealed class StageDefinition
        {
            public string Id { get; }
            public string ArabicName { get; }
            public string DistrictArabicName { get; }
            public int Difficulty { get; }
            public int WaypointCount { get; }
            public int CheckpointCount { get; }
            public int RivalCount { get; }
            public float TrafficDensityMultiplier { get; }
            public int RecommendedTrafficPoolSize { get; }
            public double TargetTimeSeconds { get; }

            /// <summary>Ordered waypoint indices that carry checkpoints (0 = start/finish).</summary>
            public int[] CheckpointWaypointIndices { get; }

            internal StageDefinition(
                string id, string arabicName, string districtArabicName, int difficulty,
                int waypointCount, int checkpointCount, int rivalCount,
                float trafficDensityMultiplier, int recommendedTrafficPoolSize,
                double targetTimeSeconds)
            {
                Id = id;
                ArabicName = arabicName;
                DistrictArabicName = districtArabicName;
                Difficulty = difficulty;
                WaypointCount = waypointCount;
                CheckpointCount = checkpointCount;
                RivalCount = rivalCount;
                TrafficDensityMultiplier = trafficDensityMultiplier;
                RecommendedTrafficPoolSize = recommendedTrafficPoolSize;
                TargetTimeSeconds = targetTimeSeconds;
                CheckpointWaypointIndices = new int[checkpointCount];
                for (var i = 0; i < checkpointCount; i++)
                    CheckpointWaypointIndices[i] = i * (waypointCount / checkpointCount);
            }
        }

        public sealed class BuildResult
        {
            public TrackRuntime Track { get; }
            public Transform Root { get; }
            public float RouteLengthMeters { get; }
            public int SceneryDrawCalls { get; }
            public int SceneryTriangles { get; }

            /// <summary>Lateral racing-line offset (m, + = right) per waypoint, apex-biased.</summary>
            public float[] RacingLineOffsets { get; }

            internal BuildResult(TrackRuntime track, Transform root, float routeLengthMeters,
                int sceneryDrawCalls, int sceneryTriangles, float[] racingLineOffsets)
            {
                Track = track;
                Root = root;
                RouteLengthMeters = routeLengthMeters;
                SceneryDrawCalls = sceneryDrawCalls;
                SceneryTriangles = sceneryTriangles;
                RacingLineOffsets = racingLineOffsets;
            }

            /// <summary>Grid slot 0 = player pole; 1..RivalCount = rivals, staggered pairs.</summary>
            public Vector3 GridPosition(int slot) => Track.GridPosition(slot);

            public Quaternion GridRotation => Track.StartRotation;
        }

        // ---- Deterministic route (pure; EditMode-testable, no GameObjects) ----

        // Authored control loop: long south straight (start/finish), fast east
        // sweeper climbing to the interchange shelf, north straight, banked
        // west sweeper home. Elevated 16–22 m the whole lap.
        private static readonly Vector3[] ControlPoints =
        {
            new(-180f, 16f, -120f), new(-60f, 16f, -128f), new(80f, 17f, -128f),
            new(180f, 18f, -110f), new(228f, 20f, -55f), new(235f, 22f, 10f),
            new(205f, 21f, 78f), new(140f, 19f, 122f), new(40f, 18f, 132f),
            new(-80f, 18f, 128f), new(-175f, 19f, 105f), new(-228f, 21f, 45f),
            new(-235f, 22f, -30f), new(-215f, 19f, -90f),
        };

        private static readonly Vector3 StartAnchor = new(-120f, 16f, -126f);

        /// <summary>Closed Catmull-Rom sampling, rotated so index 0 is on the start straight.</summary>
        public static Vector3[] RoutePoints()
        {
            var points = new Vector3[WaypointCount];
            var controls = ControlPoints.Length;
            for (var i = 0; i < WaypointCount; i++)
            {
                var t = i / (float)WaypointCount * controls;
                var segment = Mathf.FloorToInt(t) % controls;
                var u = t - Mathf.Floor(t);
                points[i] = CatmullRom(
                    ControlPoints[(segment - 1 + controls) % controls],
                    ControlPoints[segment],
                    ControlPoints[(segment + 1) % controls],
                    ControlPoints[(segment + 2) % controls], u);
            }

            var startIndex = 0;
            var best = float.MaxValue;
            for (var i = 0; i < WaypointCount; i++)
            {
                var d = (points[i] - StartAnchor).sqrMagnitude;
                if (d < best) { best = d; startIndex = i; }
            }
            if (startIndex == 0) return points;
            var rotated = new Vector3[WaypointCount];
            for (var i = 0; i < WaypointCount; i++)
                rotated[i] = points[(startIndex + i) % WaypointCount];
            return rotated;
        }

        public static float RouteLength(Vector3[] points)
        {
            var length = 0f;
            for (var i = 0; i < points.Length; i++)
                length += Vector3.Distance(points[i], points[(i + 1) % points.Length]);
            return length;
        }

        /// <summary>Signed bank (degrees) per waypoint from heading change; sweepers bank in.</summary>
        public static float BankDegrees(Vector3[] points, int index)
        {
            var n = points.Length;
            var incoming = (points[index] - points[(index - 1 + n) % n]).normalized;
            var outgoing = (points[(index + 1) % n] - points[index]).normalized;
            var turn = Vector3.SignedAngle(incoming, outgoing, Vector3.up);
            // Left turn (negative signed angle) banks the deck down to the left.
            return Mathf.Clamp(turn * 1.4f, -MaxBankDegrees, MaxBankDegrees);
        }

        /// <summary>Apex-biased lateral offset per waypoint, clamped inside the guardrails.</summary>
        public static float RacingLineOffset(Vector3[] points, int index)
        {
            var n = points.Length;
            var incoming = (points[index] - points[(index - 1 + n) % n]).normalized;
            var outgoing = (points[(index + 1) % n] - points[index]).normalized;
            var turn = Vector3.SignedAngle(incoming, outgoing, Vector3.up);
            return Mathf.Clamp(turn * 0.55f, -4.5f, 4.5f);
        }

        public static bool ValidateContract(out string reason)
        {
            if (StageId != "ring_road") { reason = "stage id drifted"; return false; }
            if (Difficulty != 4) { reason = "difficulty must be 4"; return false; }
            if (CheckpointStride * CheckpointCount != WaypointCount)
            { reason = "checkpoints must divide the waypoint loop evenly"; return false; }
            if (TrafficLaneLateral >= RoadWidth * .5f)
            { reason = "traffic lane outside deck"; return false; }
            if (RecommendedTrafficPoolSize <= 8)
            { reason = "ring road traffic must exceed the Cairo street pool"; return false; }
            if (GantryLegends.Length < 6) { reason = "too few gantry legends"; return false; }
            // Q1 corridor contract.
            if (RoadWidth < 14f || RoadWidth > 18f)
            { reason = "drivable width outside 14-18 m Q1 band"; return false; }
            if (ShoulderWidth < 2f || ShoulderWidth > 3f)
            { reason = "shoulder outside 2-3 m Q1 band"; return false; }
            if (Mathf.Abs(GuardrailInnerLateral - 11.5f) > .001f)
            { reason = "guardrail inner face must be at |lateral| 11.5"; return false; }
            if (DeckWidth < GuardrailOuterLateral * 2f - .001f)
            { reason = "deck must support the shoulder up to the guardrail"; return false; }
            if (GantryPostLateral - .225f <= GuardrailOuterLateral ||
                StartPostLateral - .35f <= GuardrailOuterLateral ||
                StreetLightLateral - .14f <= GuardrailOuterLateral ||
                ChevronLateral - 1.1f <= GuardrailOuterLateral ||
                RampCenterLateral - 3.25f <= GuardrailOuterLateral)
            { reason = "prop inside the guardrail corridor"; return false; }
            if (SupportColumnLateral + SupportColumnWidth * .5f >= RoadWidth * .5f)
            { reason = "support column reaches the drivable surface"; return false; }
            if (GantrySignBottomHeight < 5f)
            { reason = "gantry sign too low over the deck"; return false; }

            var points = RoutePoints();
            var length = RouteLength(points);
            if (length < 900f) { reason = $"route too short for longest stage: {length:0} m"; return false; }
            for (var i = 0; i < points.Length; i++)
            {
                var next = points[(i + 1) % points.Length];
                var segment = Vector3.Distance(points[i], next);
                if (segment < 4f || segment > 30f)
                { reason = $"segment {i} length {segment:0.0} m out of band"; return false; }
                if (points[i].y < MinDeckHeight)
                { reason = $"deck drops to {points[i].y:0.0} m at {i}"; return false; }
                var grade = Mathf.Abs(next.y - points[i].y) / Mathf.Max(1f, segment);
                if (grade > .08f) { reason = $"grade {grade:P0} too steep at {i}"; return false; }
                if (Mathf.Abs(BankDegrees(points, i)) > MaxBankDegrees + .001f)
                { reason = $"bank over limit at {i}"; return false; }
            }
            reason = null;
            return true;
        }

        // ---- Build ----

        public static BuildResult Build(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (!ValidateContract(out var reason))
                throw new InvalidOperationException($"RingRoadStage contract invalid: {reason}");

            var points = RoutePoints();
            var root = new GameObject("RING ROAD // الطريق الدائري // 3FAREET").transform;
            root.SetParent(parent, false);

            var batches = new BatchSet();
            // Advanced graphics: lit windows, neon strips and guardrail
            // barriers register as GPU instances on Mid+ tiers; Low /
            // no-instancing keeps the merged batches (fallback).
            var props = new InstancedPropCollector(StageId);
            batches.EnableInstancing(props);
            var track = new TrackRuntime();
            track.RoadHalfWidthMeters = RoadWidth * .5f; // 18 m drivable
            track.OwnsGuardrailColliders = true; // Q1 exact-face rail built here
            var racingLine = new float[WaypointCount];

            BuildGround(batches);
            BuildDeck(root, batches, points, track, racingLine);
            BuildPillars(batches, points);
            BuildInterchanges(batches, points);
            BuildRamps(batches, points);
            BuildGantries(root, batches, points);
            BuildStartFinish(root, batches, points);
            BuildTowerBlocks(batches, points);
            BuildStreetLights(batches, points);
            BuildChevrons(batches, points);

            var (drawCalls, triangles) = batches.Flush(root);
            props.Flush();
            var length = RouteLength(points);
            Debug.Log(
                $"AFAREET_RING_ROAD_BUILT id={StageId} waypoints={WaypointCount} " +
                $"length={length:0}m checkpoints={CheckpointCount} rivals={RivalCount} " +
                $"trafficPool={RecommendedTrafficPoolSize} drawCalls={drawCalls} triangles={triangles}");
            return new BuildResult(track, root, length, drawCalls, triangles, racingLine);
        }

        private static Quaternion FrameAt(Vector3[] points, int index)
        {
            var n = points.Length;
            var direction = (points[(index + 1) % n] - points[index]).normalized;
            return Quaternion.LookRotation(direction) *
                   Quaternion.Euler(0f, 0f, BankDegrees(points, index));
        }

        private static void BuildGround(BatchSet batches)
        {
            // City floor far below the deck + a faint street grid so the height reads.
            batches.AddBox(Batch.Ground, new Vector3(0f, -0.6f, 0f), Quaternion.identity,
                new Vector3(720f, 1f, 560f));
            for (var x = -300; x <= 300; x += 60)
                batches.AddBox(Batch.StreetGlow, new Vector3(x, 0.02f, 0f), Quaternion.identity,
                    new Vector3(.5f, .05f, 520f));
            for (var z = -240; z <= 240; z += 60)
                batches.AddBox(Batch.StreetGlow, new Vector3(0f, 0.02f, z), Quaternion.identity,
                    new Vector3(680f, .05f, .5f));
        }

        private static void BuildDeck(Transform root, BatchSet batches, Vector3[] points,
            TrackRuntime track, float[] racingLine)
        {
            for (var i = 0; i < WaypointCount; i++)
            {
                var next = points[(i + 1) % WaypointCount];
                var frame = FrameAt(points, i);
                var right = frame * Vector3.right;
                var length = Vector3.Distance(points[i], next) + .6f; // overlap joins
                var center = (points[i] + next) * .5f;

                // Deck slab (visual) + matching collider the car drives on.
                // Full DeckWidth: drivable asphalt + both shoulders + under
                // the guardrails, top flush at the route height.
                batches.AddBox(Batch.Asphalt, center - Vector3.up * (DeckThickness * .5f),
                    frame, new Vector3(DeckWidth, DeckThickness, length));
                batches.AddBox(Batch.DeckEdge, center - Vector3.up * (DeckThickness + .35f),
                    frame, new Vector3(DeckWidth + 1.2f, .7f, length));
                var colliderObject = new GameObject($"RingRoad Deck Collision {i:00}");
                colliderObject.transform.SetParent(root, false);
                colliderObject.transform.SetPositionAndRotation(center, frame);
                var collider = colliderObject.AddComponent<BoxCollider>();
                collider.size = new Vector3(DeckWidth, DeckThickness, length);
                collider.center = new Vector3(0f, -DeckThickness * .5f, 0f);

                // Shoulder strips (visual only, flush, no collider/penalty)
                // between the drivable edge and the guardrail face.
                foreach (var side in new[] { -1f, 1f })
                {
                    var shoulderCenter = center +
                        right * side * (RoadWidth * .5f + ShoulderWidth * .5f);
                    batches.AddBox(Batch.DeckEdge, shoulderCenter,
                        frame, new Vector3(ShoulderWidth, .04f, length));
                    if (i % 2 == 0) // rumble ribs across the shoulder
                        batches.AddBox(Batch.LaneMark, shoulderCenter + Vector3.up * .01f,
                            frame, new Vector3(ShoulderWidth - .2f, .04f, .35f));
                }

                // Lane dashes (3 lanes) + neon edge strips, alternating accents.
                if (i % 2 == 0)
                {
                    batches.AddBox(Batch.LaneMark, center + right * -3f + Vector3.up * .04f,
                        frame, new Vector3(.28f, .05f, length * .55f));
                    batches.AddBox(Batch.LaneMark, center + right * 3f + Vector3.up * .04f,
                        frame, new Vector3(.28f, .05f, length * .55f));
                }
                // Flush white edge line on the drivable boundary + flush
                // neon strip on the shoulder (was a raised strip at
                // |lateral| 8.6-8.9, inside the drivable surface).
                foreach (var side in new[] { -1f, 1f })
                    batches.AddBox(Batch.LaneMark,
                        center + right * side * (RoadWidth * .5f - .15f) + Vector3.up * .01f,
                        frame, new Vector3(.25f, .03f, length));
                var neon = i % 4 < 2 ? Batch.NeonCyan : Batch.NeonMagenta;
                foreach (var side in new[] { -1f, 1f })
                    batches.AddBox(neon,
                        center + right * side * (GuardrailInnerLateral - .35f) +
                        Vector3.up * .015f,
                        frame, new Vector3(.3f, .04f, length));

                // Guardrails: concrete barrier + steel top rail sitting on
                // it (no gap), both sides, inner face at |lateral| 11.5.
                // One collider per segment exactly matching the visual
                // barrier box (same center, thickness, length, height), so
                // wall contact is the visible face and slides segment to
                // segment with the .6 m join overlap.
                foreach (var side in new[] { -1f, 1f })
                {
                    var railCenter = center + right * side * GuardrailCenterLateral;
                    batches.AddBox(Batch.Concrete,
                        railCenter + Vector3.up * (GuardrailConcreteHeight * .5f),
                        frame, new Vector3(GuardrailThickness,
                            GuardrailConcreteHeight, length));
                    batches.AddBox(Batch.Steel,
                        railCenter + Vector3.up *
                            (GuardrailConcreteHeight + GuardrailSteelHeight * .5f),
                        frame, new Vector3(.18f, GuardrailSteelHeight, length));
                    var railCollider = new GameObject(
                        $"RingRoad Guardrail Collision {i:00} {(side < 0 ? "L" : "R")}");
                    railCollider.transform.SetParent(root, false);
                    railCollider.transform.SetPositionAndRotation(
                        railCenter + Vector3.up * (GuardrailHeight * .5f), frame);
                    railCollider.AddComponent<BoxCollider>().size =
                        new Vector3(GuardrailThickness, GuardrailHeight, length);
                }

                var waypoint = new GameObject($"Waypoint {i:00}").transform;
                waypoint.SetParent(root, false);
                waypoint.SetPositionAndRotation(points[i] + Vector3.up * .3f, frame);
                track.Waypoints.Add(waypoint);
                racingLine[i] = RacingLineOffset(points, i);
            }
        }

        private static void BuildPillars(BatchSet batches, Vector3[] points)
        {
            for (var i = 0; i < WaypointCount; i += 4)
            {
                var frame = FrameAt(points, i);
                var right = frame * Vector3.right;
                var deckY = points[i].y;
                foreach (var side in new[] { -1f, 1f })
                {
                    var column = points[i] + right * side * SupportColumnLateral;
                    batches.AddBox(Batch.Concrete,
                        new Vector3(column.x, deckY * .5f - .5f, column.z),
                        Quaternion.Euler(0f, frame.eulerAngles.y, 0f),
                        new Vector3(SupportColumnWidth, deckY, SupportColumnWidth));
                }
                // Crossbeam under the deck tying the pair together.
                batches.AddBox(Batch.Concrete,
                    points[i] - Vector3.up * (DeckThickness + 1.1f),
                    frame, new Vector3(RoadWidth * .85f, 1.1f, 1.8f));
                // Neon collar so pillars read at night from the deck above.
                batches.AddBox(i % 8 == 0 ? Batch.NeonCyan : Batch.NeonGold,
                    points[i] - Vector3.up * 3.2f, frame,
                    new Vector3(RoadWidth * .7f, .28f, 2.1f));
            }
        }

        private static void BuildInterchanges(BatchSet batches, Vector3[] points)
        {
            // Three overpasses crossing above the racing deck (visual only,
            // clear of the car: soffit >= 7 m over the deck surface).
            foreach (var index in new[] { 20, 52, 80 })
            {
                var frame = FrameAt(points, index);
                var right = frame * Vector3.right;
                var forward = frame * Vector3.forward;
                var basePoint = points[index] + Vector3.up * 8.5f;
                var crossFrame = Quaternion.LookRotation(right);
                for (var s = -4; s <= 4; s++)
                {
                    var center = basePoint + right * (s * 13f) +
                                 Vector3.up * (Mathf.Cos(s / 4f * Mathf.PI * .5f) * 1.6f);
                    batches.AddBox(Batch.Asphalt, center, crossFrame,
                        new Vector3(11f, .9f, 13.6f));
                    foreach (var side in new[] { -1f, 1f })
                        batches.AddBox(Batch.Concrete,
                            center + forward * side * 5.6f + Vector3.up * .55f,
                            crossFrame, new Vector3(.5f, 1.1f, 13.6f));
                    batches.AddBox(Batch.NeonCyan, center + forward * 5.6f + Vector3.up * 1.2f,
                        crossFrame, new Vector3(.22f, .18f, 13.6f));
                    if (s % 2 == 0 && s != 0)
                    {
                        var pillarTop = center.y - .5f;
                        batches.AddBox(Batch.Concrete,
                            new Vector3(center.x, pillarTop * .5f, center.z),
                            Quaternion.identity, new Vector3(1.8f, pillarTop, 1.8f));
                    }
                }
            }
        }

        private static void BuildRamps(BatchSet batches, Vector3[] points)
        {
            // Visual on/off ramps peeling away from the deck and descending
            // toward the city grid. Not part of the racing route, no colliders,
            // guardrailed so they read as highway furniture, not shortcuts.
            foreach (var (index, side, rising) in new[]
                     { (12, 1f, true), (36, -1f, false), (62, 1f, false), (88, -1f, true) })
            {
                var frame = FrameAt(points, index);
                var right = frame * Vector3.right;
                var forward = frame * Vector3.forward;
                var start = points[index] + right * side * RampCenterLateral;
                for (var s = 0; s < 10; s++)
                {
                    var u = s / 9f;
                    var center = start + forward * (s * 9f) +
                                 right * side * (u * u * 46f) +
                                 Vector3.up * (rising ? u * 6f : -u * u * (points[index].y - 2f));
                    var yaw = frame.eulerAngles.y + side * u * 38f;
                    var rampFrame = Quaternion.Euler(0f, yaw, 0f);
                    batches.AddBox(Batch.Asphalt, center - Vector3.up * .45f, rampFrame,
                        new Vector3(6.5f, .9f, 10f));
                    foreach (var edge in new[] { -1f, 1f })
                        batches.AddBox(Batch.Concrete,
                            center + rampFrame * Vector3.right * edge * 3.4f + Vector3.up * .45f,
                            rampFrame, new Vector3(.45f, .9f, 10f));
                    batches.AddBox(Batch.NeonGold,
                        center + rampFrame * Vector3.right * side * 3.4f + Vector3.up * 1f,
                        rampFrame, new Vector3(.2f, .16f, 10f));
                    if (s % 3 == 0 && center.y > 3f)
                        batches.AddBox(Batch.Concrete,
                            new Vector3(center.x, center.y * .5f - .5f, center.z),
                            Quaternion.identity, new Vector3(1.3f, center.y, 1.3f));
                }
            }
        }

        private static void BuildGantries(Transform root, BatchSet batches, Vector3[] points)
        {
            for (var g = 0; g < GantryLegends.Length; g++)
            {
                var index = (g * 12 + 6) % WaypointCount;
                var frame = FrameAt(points, index);
                var right = frame * Vector3.right;
                var center = points[index];
                // Posts behind the guardrail (inner edge 12.375 > 12.05);
                // sign panel bottom at GantrySignBottomHeight (5 m) so it
                // clears car and chase camera.
                foreach (var side in new[] { -1f, 1f })
                    batches.AddBox(Batch.Steel,
                        center + right * side * GantryPostLateral + Vector3.up * 3.1f,
                        frame, new Vector3(.45f, 9f, .45f));
                batches.AddBox(Batch.Steel, center + Vector3.up * 7.4f, frame,
                    new Vector3(GantryPostLateral * 2f + .45f, .5f, .5f));
                batches.AddBox(Batch.SignPanel,
                    center + Vector3.up * (GantrySignBottomHeight + 1.05f), frame,
                    new Vector3(11f, 2.1f, .28f));
                batches.AddBox(Batch.NeonCyan,
                    center + Vector3.up * (GantrySignBottomHeight + 2.17f), frame,
                    new Vector3(11f, .16f, .34f));

                // Original Arabic legend. NOTE: Unity's default font has no
                // Arabic shaping; the integrator should swap in an Arabic-
                // capable TMP/font asset — the text content is final.
                var label = new GameObject($"RingRoad Gantry Sign {g}");
                label.transform.SetParent(root, false);
                label.transform.SetPositionAndRotation(
                    center - (frame * Vector3.forward) * .22f +
                    Vector3.up * (GantrySignBottomHeight + 1.05f),
                    frame * Quaternion.Euler(0f, 180f, 0f));
                var text = label.AddComponent<TextMesh>();
                text.text = GantryLegends[g];
                text.fontSize = 64;
                text.characterSize = .11f;
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.color = Color.white;
            }
        }

        private static void BuildStartFinish(Transform root, BatchSet batches, Vector3[] points)
        {
            var frame = FrameAt(points, 0);
            var right = frame * Vector3.right;
            var center = points[0];
            foreach (var side in new[] { -1f, 1f })
            {
                // Posts behind the guardrail (inner edge 12.25 > 12.05).
                batches.AddBox(Batch.Steel,
                    center + right * side * StartPostLateral + Vector3.up * 3.5f,
                    frame, new Vector3(.7f, 9.8f, .7f));
                batches.AddBox(side < 0 ? Batch.NeonCyan : Batch.NeonMagenta,
                    center + right * side * StartPostLateral + Vector3.up * 8.7f,
                    frame, new Vector3(.9f, .5f, .9f));
            }
            batches.AddBox(Batch.Steel, center + Vector3.up * 8.55f, frame,
                new Vector3(StartPostLateral * 2f + .7f, .5f, .5f));
            batches.AddBox(Batch.SignPanel, center + Vector3.up * 7.9f, frame,
                new Vector3(RoadWidth + 3.2f, 1.7f, .4f));
            batches.AddBox(Batch.NeonGold, center + Vector3.up * 6.95f, frame,
                new Vector3(RoadWidth + 3.2f, .22f, .46f));

            // Chequered start strip across the deck.
            for (var col = 0; col < 12; col++)
            for (var row = 0; row < 2; row++)
                batches.AddBox((col + row) % 2 == 0 ? Batch.LaneMark : Batch.Asphalt,
                    center + right * (-RoadWidth * .5f + (col + .5f) * RoadWidth / 12f) +
                    frame * Vector3.forward * (row - .5f) * 1.4f + Vector3.up * .05f,
                    frame, new Vector3(RoadWidth / 12f, .06f, 1.4f));

            var label = new GameObject("RingRoad Start Finish Sign");
            label.transform.SetParent(root, false);
            label.transform.SetPositionAndRotation(
                center - frame * Vector3.forward * .3f + Vector3.up * 7.9f,
                frame * Quaternion.Euler(0f, 180f, 0f));
            var text = label.AddComponent<TextMesh>();
            text.text = "الطريق الدائري";
            text.fontSize = 80;
            text.characterSize = .13f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, .85f, .4f);
        }

        private static void BuildTowerBlocks(BatchSet batches, Vector3[] points)
        {
            // Nasr City tower blocks flanking the elevated deck, lit windows
            // merged into two emissive batches. Deterministic hash placement,
            // kept clear of the deck + ramp envelope.
            for (var i = 0; i < WaypointCount; i += 3)
            {
                var frame = FrameAt(points, i);
                var right = frame * Vector3.right;
                foreach (var side in new[] { -1f, 1f })
                {
                    var seed = i * 31 + (side > 0 ? 7 : 13);
                    var hash = Hash01(seed);
                    if (hash < .18f) continue; // gaps so the skyline breathes
                    var offset = RoadWidth * .5f + 26f + Hash01(seed + 1) * 34f;
                    var basePos = points[i] + right * side * offset;
                    var width = 13f + Hash01(seed + 2) * 9f;
                    var depth = 12f + Hash01(seed + 3) * 8f;
                    var height = 24f + Hash01(seed + 4) * 42f;
                    var yaw = Quaternion.Euler(0f, frame.eulerAngles.y + (Hash01(seed + 5) - .5f) * 24f, 0f);
                    var facade = Hash01(seed + 6) < .5f ? Batch.TowerA : Batch.TowerB;
                    batches.AddBox(facade, new Vector3(basePos.x, height * .5f, basePos.z),
                        yaw, new Vector3(width, height, depth));
                    batches.AddBox(Batch.NeonMagenta,
                        new Vector3(basePos.x, height + .25f, basePos.z), yaw,
                        new Vector3(width * .7f, .35f, depth * .7f));

                    // Lit windows on the deck-facing facade only (perf).
                    var facing = yaw * Vector3.forward * (side > 0 ? -1f : 1f);
                    var across = yaw * Vector3.right;
                    var floors = Mathf.Min(14, Mathf.FloorToInt(height / 3.4f));
                    for (var floor = 1; floor < floors; floor++)
                    for (var col = -2; col <= 2; col++)
                    {
                        if (Hash01(seed * 101 + floor * 17 + col * 7) < .45f) continue;
                        var windowPos = new Vector3(basePos.x, floor * 3.4f, basePos.z) +
                                        facing * (depth * .5f + .06f) +
                                        across * (col * width * .17f);
                        batches.AddBox(
                            Hash01(seed + floor + col) < .7f ? Batch.WindowWarm : Batch.WindowCool,
                            windowPos, yaw, new Vector3(1.15f, 1.5f, .1f));
                    }
                }
            }
        }

        private static void BuildStreetLights(BatchSet batches, Vector3[] points)
        {
            // Median light masts with twin emissive heads — no real lights,
            // the night grade comes from emissive + existing scene lighting.
            for (var i = 0; i < WaypointCount; i += 4)
            {
                var frame = FrameAt(points, i);
                var right = frame * Vector3.right;
                var side = i % 8 == 0 ? 1f : -1f;
                // Mast behind the guardrail (was on the rail centerline);
                // arm/head overhead at 8.65 m, clear of car and camera.
                var basePos = points[i] + right * side * StreetLightLateral;
                batches.AddBox(Batch.Steel, basePos + Vector3.up * 3.7f, frame,
                    new Vector3(.28f, 10.2f, .28f));
                batches.AddBox(Batch.Steel,
                    basePos - right * side * 2.2f + Vector3.up * 8.8f, frame,
                    new Vector3(4.6f, .22f, .22f));
                batches.AddBox(Batch.WindowWarm,
                    basePos - right * side * 4f + Vector3.up * 8.65f, frame,
                    new Vector3(1.5f, .18f, .5f));
            }
        }

        private static void BuildChevrons(BatchSet batches, Vector3[] points)
        {
            // Glowing chevron boards behind the guardrail on the outside of
            // the banked sweepers (NFS §2 readability). Visual only, no
            // collider, board inner edge at |lateral| 12.3 > rail outer
            // face 12.05.
            for (var i = 0; i < WaypointCount; i += 4)
            {
                var bank = BankDegrees(points, i);
                if (Mathf.Abs(bank) < 5.5f) continue;
                var frame = FrameAt(points, i);
                var right = frame * Vector3.right;
                var side = bank < 0f ? 1f : -1f; // outside of the turn
                var board = points[i] + right * side * ChevronLateral +
                            Vector3.up * 1.7f;
                batches.AddBox(Batch.SignPanel, board, frame,
                    new Vector3(2.2f, .95f, .14f));
                foreach (var post in new[] { -.8f, .8f })
                    batches.AddBox(Batch.Steel,
                        points[i] + right * (side * ChevronLateral + post) -
                        Vector3.up * .05f,
                        frame, new Vector3(.16f, 2.7f, .16f));
                // Two diagonal stripes forming a chevron pointing into the
                // turn (toward -side).
                foreach (var stripe in new[] { -.45f, .45f })
                    batches.AddBox(Batch.NeonGold,
                        board + right * stripe -
                        (frame * Vector3.forward) * .1f,
                        frame * Quaternion.Euler(0f, 0f, side * 45f),
                        new Vector3(.95f, .26f, .06f));
            }
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            var u2 = u * u;
            var u3 = u2 * u;
            return .5f * (2f * p1 + (-p0 + p2) * u +
                          (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 +
                          (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
        }

        private static float Hash01(int seed)
        {
            unchecked
            {
                var h = (uint)(seed * 374761393 + 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // ---- Batched geometry: one merged mesh per material ----

        private enum Batch
        {
            Asphalt, DeckEdge, Concrete, Steel, LaneMark, SignPanel,
            NeonCyan, NeonMagenta, NeonGold, TowerA, TowerB,
            WindowWarm, WindowCool, Ground, StreetGlow,
        }

        private sealed class BatchSet
        {
            private readonly Dictionary<Batch, MeshBuilder> builders = new();
            private InstancedPropCollector props;

            public void EnableInstancing(InstancedPropCollector collector) =>
                props = collector;

            private static bool IsInstancedProp(Batch batch) =>
                batch == Batch.WindowWarm || batch == Batch.WindowCool ||
                batch == Batch.NeonCyan || batch == Batch.NeonMagenta ||
                batch == Batch.NeonGold || batch == Batch.Concrete ||
                batch == Batch.Steel;

            public void AddBox(Batch batch, Vector3 center, Quaternion rotation, Vector3 size)
            {
                if (props != null && IsInstancedProp(batch) &&
                    props.TryAddBox(MaterialFor(batch), center, size, rotation))
                    return;
                if (!builders.TryGetValue(batch, out var builder))
                    builders[batch] = builder = new MeshBuilder();
                builder.AddBox(center, rotation, size);
            }

            public (int drawCalls, int triangles) Flush(Transform root)
            {
                var drawCalls = 0;
                var triangles = 0;
                foreach (var pair in builders)
                {
                    var mesh = pair.Value.ToMesh($"RingRoad {pair.Key}");
                    var obj = new GameObject($"RingRoad Batch {pair.Key}");
                    obj.transform.SetParent(root, false);
                    obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = obj.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = MaterialFor(pair.Key);
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    drawCalls++;
                    triangles += mesh.triangles.Length / 3;
                }
                return (drawCalls, triangles);
            }

            private static Material MaterialFor(Batch batch) => batch switch
            {
                // Rain stage: wet-road PBR set at full _Wetness with
                // planar reflections; Lit fallback if shader missing.
                Batch.Asphalt => PbrMaterialFactory.Create(
                    "RingRoadDeckPbr", new Color(.13f, .14f, .18f),
                    PbrSurface.WetRoad,
                    StageGraphicsProfiles.ForStage(StageId).RoadWetness,
                    .1f, .9f, Color.black, Vector2.one, 0.9f)
                    ?? RuntimeMaterials.Lit(new Color(.13f, .14f, .18f), .1f, .5f),
                Batch.DeckEdge => RuntimeMaterials.Lit(new Color(.3f, .28f, .3f), .05f, .35f),
                Batch.Concrete => RuntimeMaterials.Lit(new Color(.42f, .4f, .42f), .05f, .4f),
                Batch.Steel => RuntimeMaterials.Lit(new Color(.35f, .38f, .44f), .6f, .6f),
                Batch.LaneMark => RuntimeMaterials.Lit(new Color(.9f, .92f, .95f), 0f, .4f, .35f),
                Batch.SignPanel => RuntimeMaterials.Lit(new Color(.04f, .3f, .18f), .2f, .5f, .5f),
                Batch.NeonCyan => RuntimeMaterials.Lit(new Color(0f, .75f, 1f), .25f, .85f, 4.2f),
                Batch.NeonMagenta => RuntimeMaterials.Lit(new Color(1f, .08f, .5f), .25f, .85f, 3.8f),
                Batch.NeonGold => RuntimeMaterials.Lit(new Color(1f, .55f, .08f), .25f, .85f, 3.4f),
                Batch.TowerA => RuntimeMaterials.Lit(new Color(.32f, .27f, .3f), .1f, .35f),
                Batch.TowerB => RuntimeMaterials.Lit(new Color(.24f, .26f, .34f), .15f, .4f),
                Batch.WindowWarm => RuntimeMaterials.Lit(new Color(1f, .72f, .35f), 0f, .6f, 2.6f),
                Batch.WindowCool => RuntimeMaterials.Lit(new Color(.65f, .85f, 1f), 0f, .6f, 2.2f),
                Batch.Ground => RuntimeMaterials.Lit(new Color(.1f, .09f, .13f), 0f, .15f),
                _ => RuntimeMaterials.Lit(new Color(1f, .6f, .2f), 0f, .5f, .8f),
            };
        }

        private sealed class MeshBuilder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int> indices = new();

            private static readonly Vector3[] FaceNormals =
            {
                Vector3.right, Vector3.left, Vector3.up,
                Vector3.down, Vector3.forward, Vector3.back,
            };

            public void AddBox(Vector3 center, Quaternion rotation, Vector3 size)
            {
                var half = size * .5f;
                for (var face = 0; face < 6; face++)
                {
                    var normal = FaceNormals[face];
                    var tangent = Mathf.Abs(normal.y) > .5f
                        ? Vector3.right
                        : Vector3.Cross(Vector3.up, normal);
                    var bitangent = Vector3.Cross(normal, tangent);
                    var faceCenter = Vector3.Scale(normal, half);
                    var tExtent = Vector3.Scale(tangent, half);
                    var bExtent = Vector3.Scale(bitangent, half);
                    var baseIndex = vertices.Count;
                    AddVertex(center, rotation, faceCenter - tExtent - bExtent, normal);
                    AddVertex(center, rotation, faceCenter + tExtent - bExtent, normal);
                    AddVertex(center, rotation, faceCenter + tExtent + bExtent, normal);
                    AddVertex(center, rotation, faceCenter - tExtent + bExtent, normal);
                    indices.Add(baseIndex); indices.Add(baseIndex + 1); indices.Add(baseIndex + 2);
                    indices.Add(baseIndex); indices.Add(baseIndex + 2); indices.Add(baseIndex + 3);
                }
            }

            private void AddVertex(Vector3 center, Quaternion rotation, Vector3 local, Vector3 normal)
            {
                var world = center + rotation * local;
                vertices.Add(world);
                var worldNormal = rotation * normal;
                normals.Add(worldNormal);
                // World-planar UVs so the PBR deck gets texture detail.
                const float scale = 0.25f; // one texture tile per 4 m
                var ax = Mathf.Abs(worldNormal.x);
                var ay = Mathf.Abs(worldNormal.y);
                var az = Mathf.Abs(worldNormal.z);
                uvs.Add(ay >= ax && ay >= az
                    ? new Vector2(world.x, world.z) * scale
                    : az >= ax
                        ? new Vector2(world.x, world.y) * scale
                        : new Vector2(world.z, world.y) * scale);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (vertices.Count > 65535)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.RecalculateTangents();
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
