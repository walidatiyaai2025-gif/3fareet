using System;
using System.Collections.Generic;
using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.World.Stages
{
    /// <summary>
    /// Immutable description of the Giza stage, consumed by stage-select /
    /// career wiring (Worker 5). Pure data: no scene objects are created by
    /// reading it, so EditMode tests and menus can use it freely.
    /// </summary>
    public sealed class GizaStageDefinition
    {
        public string Id { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        public int Difficulty { get; }
        public int RivalCount { get; }
        public int WaypointCount { get; }
        public int CheckpointCount { get; }
        public int VisualCheckpointGateCount { get; }
        public float RoadWidthMeters { get; }
        public float ApproximateLengthMeters { get; }

        internal GizaStageDefinition(
            string id, string arabicName, string englishName, int difficulty,
            int rivalCount, int waypointCount, int visualCheckpointGateCount,
            float roadWidthMeters, float approximateLengthMeters)
        {
            Id = id;
            ArabicName = arabicName;
            EnglishName = englishName;
            Difficulty = difficulty;
            RivalCount = rivalCount;
            WaypointCount = waypointCount;
            // RaceCheckpointRuntimeBuilder.Build creates one ordered trigger
            // per waypoint, so the checkpoint count equals the waypoint count.
            CheckpointCount = waypointCount;
            VisualCheckpointGateCount = visualCheckpointGateCount;
            RoadWidthMeters = roadWidthMeters;
            ApproximateLengthMeters = approximateLengthMeters;
        }
    }

    /// <summary>
    /// «الأهرامات والجيزة» — Giza plateau at golden dusk, difficulty 3.
    ///
    /// A full-3D authored procedural stage: a ~800 m closed desert circuit of
    /// sweeping fast corners (minimum corner radius ~48 m) looping around
    /// three stepped-course pyramids and an original low-poly sphinx
    /// silhouette, with 2.5 m sand shoulders, a continuous dark-metal
    /// guardrail at |lateral| 9.5 m, and dunes, palm clusters, camel
    /// props, souvenir stalls, ruined stone walls, chevron signs,
    /// checkpoint gates and a start/finish gantry. Every mesh is generated in code from primitives
    /// authored here; no external or copied assets are used.
    ///
    /// Contract with the existing runtime (same shape as CairoTrackBuilder):
    /// <see cref="Build"/> returns a <see cref="TrackRuntime"/> whose ordered
    /// waypoints are the racing line. Worker 5 wiring, mirroring
    /// AfareetBootstrap.Build but selecting this stage:
    ///
    ///   var track = Afareet.World.Stages.GizaStage.Build(transform);
    ///   Afareet.World.Stages.GizaStage.ApplyDuskLighting(transform);
    ///   var player = CarFactory.CreatePlayer(track.StartPosition,
    ///       track.StartRotation, transform, vehicleConfig, equippedVehicleId);
    ///   race.Configure(player, track);   // RaceDirector builds the ordered
    ///                                    // checkpoint triggers from the track
    ///   for (var i = 0; i &lt; GizaStage.RivalCount; i++)
    ///   {
    ///       var ai = CarFactory.CreateRival(i, track.GridPosition(i + 1),
    ///           track.StartRotation, transform, vehicleConfig);
    ///       ai.gameObject.AddComponent&lt;AiRacer&gt;().Configure(track.Waypoints, i);
    ///       race.RegisterRival(ai);
    ///   }
    ///
    /// Career/stage-select registration (Worker 5, shared files):
    ///   stage id "giza", Arabic name «الأهرامات والجيزة», difficulty 3 —
    ///   e.g. a CareerRaceNode(trackId: GizaStage.StageId, ...) or the stage
    ///   catalogue entry built from GizaStage.Definition.
    ///
    /// Notes for wiring: CairoNightLightingPass and CairoTrafficPass are
    /// self-installing and re-apply Cairo night fog/ambient (and Cairo
    /// traffic) on a timer; gate them off for this stage or they will fight
    /// <see cref="ApplyDuskLighting"/>. This file lives in Afareet.World,
    /// which Afareet.Race/Afareet.Traffic reference, so it deliberately does
    /// not reference them back (that would be an assembly cycle); checkpoint,
    /// AI and traffic reuse happens through the TrackRuntime above.
    ///
    /// Performance: all static geometry is batched into one mesh per material
    /// (about two dozen renderers total, well under the triangle budget
    /// below), materials come from the shared RuntimeMaterials cache, and
    /// nothing here runs per frame — there is no Update and therefore no
    /// per-frame allocation.
    /// </summary>
    public static class GizaStage
    {
        public const string StageId = "giza";
        public const string ArabicName = "الأهرامات والجيزة";
        public const string EnglishName = "Pyramids of Giza";
        public const int Difficulty = 3;
        public const int RivalCount = 3;
        public const int WaypointCount = 96;
        public const int VisualCheckpointGateCount = 8;
        public const float RoadWidthMeters = 14f;

        /// <summary>Hard budgets the build is authored to stay inside.
        /// Collider budget includes the continuous both-sides guardrail
        /// (one exact-face box per route segment per side = 192).</summary>
        public const int MaxRendererCount = 40;
        public const int MaxTriangleCount = 90000;
        public const int MaxColliderCount = 420;

        // Q1 track-surface standard (NFS instructions §2): 14 m drivable
        // asphalt (half-width 7 m), a 2.5 m non-collidable sand shoulder
        // each side, then a continuous guardrail whose inner face sits at
        // |lateral| = 9.5 m. Every collidable prop lives behind that face.
        public const float ShoulderWidthMeters = 2.5f;
        public const float GuardrailFaceOffsetMeters =
            RoadWidthMeters * .5f + ShoulderWidthMeters; // 9.5 m

        private const float RoadHalfWidth = RoadWidthMeters * .5f;
        private const float ShoulderWidth = ShoulderWidthMeters;
        private const float GuardrailThickness = .3f;
        private const float GuardrailHeight = 1.02f;
        // Ruined stone walling behind the guardrail (outside of corners):
        // cap inner face at 10.3 m, clear of the guardrail back (9.8 m).
        private const float WallOffset = GuardrailFaceOffsetMeters + 1.25f;

        // Closed-loop control polygon (x, z), counter-clockwise seen from
        // above, starting on the southern straight heading east so the rival
        // grid stacks back along it. Catmull-Rom sampling smooths this into
        // sweeping corners; the pyramids/sphinx sit inside the loop.
        private static readonly Vector2[] ControlPoints =
        {
            new Vector2(-20f, -115f), new Vector2(60f, -110f),
            new Vector2(120f, -70f), new Vector2(135f, -5f),
            new Vector2(105f, 55f), new Vector2(55f, 95f),
            new Vector2(-10f, 110f), new Vector2(-75f, 95f),
            new Vector2(-125f, 45f), new Vector2(-140f, -20f),
            new Vector2(-125f, -70f), new Vector2(-90f, -95f),
        };

        private static GizaStageDefinition definition;

        public static GizaStageDefinition Definition => definition ??= new GizaStageDefinition(
            StageId, ArabicName, EnglishName, Difficulty, RivalCount,
            WaypointCount, VisualCheckpointGateCount, RoadWidthMeters,
            RouteLength(SampleRoute(WaypointCount)));

        /// <summary>Copy of the authored control polygon (x, z), loop order.</summary>
        public static Vector2[] RouteControlPoints() =>
            (Vector2[])ControlPoints.Clone();

        /// <summary>
        /// Pure route sampling (no scene objects): closed Catmull-Rom through
        /// the control polygon. <paramref name="count"/> must be a multiple of
        /// the control-point count so every control point is hit exactly.
        /// </summary>
        public static Vector3[] SampleRoute(int count)
        {
            if (count < ControlPoints.Length || count % ControlPoints.Length != 0)
                throw new ArgumentOutOfRangeException(nameof(count),
                    $"Sample count must be a positive multiple of {ControlPoints.Length}.");

            var perSegment = count / ControlPoints.Length;
            var route = new Vector3[count];
            var n = ControlPoints.Length;
            for (var i = 0; i < n; i++)
            {
                var p0 = ControlPoints[(i - 1 + n) % n];
                var p1 = ControlPoints[i];
                var p2 = ControlPoints[(i + 1) % n];
                var p3 = ControlPoints[(i + 2) % n];
                for (var j = 0; j < perSegment; j++)
                {
                    var t = j / (float)perSegment;
                    var point = CatmullRom(p0, p1, p2, p3, t);
                    route[i * perSegment + j] = new Vector3(point.x, 0f, point.y);
                }
            }
            return route;
        }

        /// <summary>Closed-loop length of a sampled route, in metres.</summary>
        public static float RouteLength(Vector3[] route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            if (route.Length < 2) return 0f;
            var length = 0f;
            for (var i = 0; i < route.Length; i++)
                length += Vector3.Distance(route[i], route[(i + 1) % route.Length]);
            return length;
        }

        /// <summary>
        /// Tightest corner on the sampled route (circumradius of consecutive
        /// triples). Giza is authored as sweeping fast corners, so this stays
        /// large; tests pin the floor.
        /// </summary>
        public static float MinCornerRadius(Vector3[] route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            if (route.Length < 3) return float.PositiveInfinity;
            var min = float.PositiveInfinity;
            for (var i = 0; i < route.Length; i++)
            {
                var a = route[(i - 1 + route.Length) % route.Length];
                var b = route[i];
                var c = route[(i + 1) % route.Length];
                var area2 = Mathf.Abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x));
                if (area2 < .0001f) continue;
                var radius = Vector3.Distance(a, b) * Vector3.Distance(b, c) *
                             Vector3.Distance(c, a) / (2f * area2);
                if (radius < min) min = radius;
            }
            return min;
        }

        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return .5f * (2f * p1
                          + (-p0 + p2) * t
                          + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                          + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // ------------------------------------------------------------------
        // Scene build
        // ------------------------------------------------------------------

        /// <summary>
        /// Builds the whole stage under <paramref name="parent"/> and returns
        /// the racing-line track (waypoints double as ordered checkpoints and
        /// the AI path, exactly like CairoTrackBuilder.Build).
        /// </summary>
        public static TrackRuntime Build(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));

            var root = new GameObject("GIZA PYRAMIDS // 3FAREET").transform;
            root.SetParent(parent, false);

            var route = SampleRoute(WaypointCount);
            var frames = ComputeFrames(route);
            var palette = new Palette();
            var batches = new BatchSet();
            // Advanced graphics: palm fronds/trunks, reflector glow,
            // rocks and scrub register as GPU instances on Mid+ tiers;
            // Low / no-instancing keeps the merged batches (fallback).
            var props = new InstancedPropCollector(StageId);
            batches.EnableInstancing(props,
                new[] { palette.PalmFrond, palette.PalmFrondDry, palette.AmberGlow },
                new[] { palette.PalmTrunk, palette.Scrub },
                new[] { palette.Rock, palette.AmberGlow });

            BuildGroundAndSky(batches, palette);
            BuildRoad(batches, palette, route, frames);
            AddRoadCollision(root, route, frames);
            BuildWallsAndPosts(batches, palette, route, frames, root);
            BuildLandmarks(batches, palette, root);
            BuildDunesRocksAndScrub(batches, palette, route, frames);
            BuildPalmsCamelsAndStalls(batches, palette, route, frames, root);

            var track = new TrackRuntime();
            track.OwnsGuardrailColliders = true; // Q1 exact-face rail built here
            for (var i = 0; i < route.Length; i++)
            {
                var waypoint = new GameObject($"Waypoint {i:00}").transform;
                waypoint.SetParent(root, false);
                waypoint.SetPositionAndRotation(
                    route[i] + Vector3.up * .3f,
                    Quaternion.LookRotation(frames[i].Forward));
                track.Waypoints.Add(waypoint);
            }

            BuildCheckpointGates(batches, palette, route, frames, root);
            BuildStartGantry(batches, palette, route[0], frames[0], root);

            var stats = batches.Flush(root);
            props.Flush();
            Debug.Log(
                $"AFAREET_GIZA_STAGE_ACTIVE id={StageId} difficulty={Difficulty} " +
                $"waypoints={track.Waypoints.Count} length={RouteLength(route):0}m " +
                $"renderers={stats.Renderers} triangles={stats.Triangles}");
            return track;
        }

        /// <summary>
        /// Golden-dusk lighting: warm trilight ambient, amber fog and a low
        /// sun. Call once after Build (Worker 5); also retints the main
        /// camera clear colour. Reuses an existing "Giza Dusk Sun" if present
        /// so repeat calls do not stack lights.
        /// </summary>
        public static void ApplyDuskLighting(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.55f, .42f, .48f);
            RenderSettings.ambientEquatorColor = new Color(.72f, .50f, .34f);
            RenderSettings.ambientGroundColor = new Color(.38f, .26f, .18f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = .35f;
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(.86f, .55f, .32f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .0012f;

            var camera = Camera.main;
            if (camera != null)
                camera.backgroundColor = new Color(.92f, .52f, .28f);

            var existing = parent.Find("Giza Dusk Sun");
            var sun = existing != null
                ? existing.GetComponent<Light>()
                : new GameObject("Giza Dusk Sun").AddComponent<Light>();
            sun.transform.SetParent(parent, false);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, .62f, .34f);
            sun.intensity = 1.9f;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = .02f;
            sun.shadowNormalBias = .3f;
            // Low in the west, raking across the plateau toward the road.
            sun.transform.rotation = Quaternion.Euler(16f, -102f, 0f);
        }

        private readonly struct Frame
        {
            public readonly Vector3 Forward;
            public readonly Vector3 Right;
            public Frame(Vector3 forward)
            {
                Forward = forward;
                Right = new Vector3(forward.z, 0f, -forward.x);
            }
        }

        private static Frame[] ComputeFrames(Vector3[] route)
        {
            var frames = new Frame[route.Length];
            for (var i = 0; i < route.Length; i++)
            {
                var prev = route[(i - 1 + route.Length) % route.Length];
                var next = route[(i + 1) % route.Length];
                frames[i] = new Frame((next - prev).normalized);
            }
            return frames;
        }

        /// <summary>Deterministic 0..1 hash so dressing is stable per build.</summary>
        private static float Hash(int seed)
        {
            unchecked
            {
                var x = (uint)(seed * 2654435761u + 2246822519u);
                x ^= x >> 13;
                x *= 3266489917u;
                x ^= x >> 16;
                return (x & 0xFFFFFF) / 16777215f;
            }
        }

        // ------------------------------------------------------------------
        // Palette (shared cached materials; one batch per entry)
        // ------------------------------------------------------------------

        private sealed class Palette
        {
            public readonly Material Asphalt = Pbr("GizaRoadPbr",
                new Color(.23f, .20f, .19f), PbrSurface.Asphalt,
                StageGraphicsProfiles.ForStage(StageId).RoadWetness,
                .05f, .4f, Color.black, Vector2.one, 0.25f)
                ?? Lit(new Color(.23f, .20f, .19f), .05f, .35f);
            public readonly Material SandShoulder = Pbr("GizaSandPbr",
                new Color(.76f, .58f, .36f), PbrSurface.DesertSand,
                0f, 0f, .12f, Color.black, Vector2.one, 0.1f)
                ?? Lit(new Color(.76f, .58f, .36f), 0f, .12f);
            public readonly Material DesertFloor = Lit(new Color(.80f, .62f, .40f), 0f, .10f);
            public readonly Material Plateau = Lit(new Color(.70f, .53f, .34f), 0f, .14f);
            public readonly Material DuneLight = Lit(new Color(.85f, .66f, .42f), 0f, .10f);
            public readonly Material DuneShade = Lit(new Color(.72f, .52f, .32f), 0f, .10f);
            public readonly Material StoneLight = Lit(new Color(.78f, .64f, .44f), .02f, .22f);
            public readonly Material StoneDark = Lit(new Color(.64f, .50f, .34f), .02f, .20f);
            public readonly Material StoneWall = Lit(new Color(.58f, .46f, .33f), .02f, .18f);
            public readonly Material GuardrailMetal =
                Lit(new Color(.16f, .18f, .20f), .65f, .55f);
            public readonly Material RoadPaint = Lit(new Color(.92f, .88f, .78f), 0f, .30f);
            public readonly Material PaintDark = Lit(new Color(.10f, .09f, .09f), 0f, .30f);
            public readonly Material GoldGlow = Glow(new Color(1f, .62f, .16f), 1.6f);
            public readonly Material AmberGlow = Glow(new Color(1f, .48f, .10f), 2.2f);
            public readonly Material TealGlow = Glow(new Color(.05f, .75f, .70f), 1.5f);
            public readonly Material PalmTrunk = Lit(new Color(.45f, .32f, .20f), 0f, .18f);
            public readonly Material PalmFrond = Lit(new Color(.16f, .42f, .20f), 0f, .25f);
            public readonly Material PalmFrondDry = Lit(new Color(.38f, .46f, .18f), 0f, .22f);
            public readonly Material CamelHide = Lit(new Color(.72f, .54f, .34f), 0f, .28f);
            public readonly Material CamelDark = Lit(new Color(.55f, .40f, .25f), 0f, .25f);
            public readonly Material StallWood = Lit(new Color(.48f, .30f, .17f), 0f, .22f);
            public readonly Material CanvasRed = Lit(new Color(.72f, .20f, .16f), 0f, .35f);
            public readonly Material CanvasTeal = Lit(new Color(.10f, .48f, .48f), 0f, .35f);
            public readonly Material CanvasCream = Lit(new Color(.90f, .82f, .66f), 0f, .35f);
            public readonly Material Clay = Lit(new Color(.62f, .34f, .20f), .05f, .40f);
            public readonly Material Rock = Lit(new Color(.55f, .45f, .36f), 0f, .15f);
            public readonly Material Scrub = Lit(new Color(.30f, .40f, .18f), 0f, .20f);
            public readonly Material SkyHorizon = Glow(new Color(1f, .55f, .24f), 1.15f);
            public readonly Material SkyMid = Glow(new Color(.94f, .48f, .34f), .95f);
            public readonly Material SkyUpper = Glow(new Color(.55f, .34f, .52f), .80f);
            public readonly Material SkyZenith = Glow(new Color(.24f, .22f, .45f), .70f);
            public readonly Material SunDisc = Glow(new Color(1f, .72f, .34f), 2.6f);
            public readonly Material Cloud = Glow(new Color(.96f, .58f, .42f), .55f);

            private static Material Lit(Color color, float metallic, float smoothness) =>
                RuntimeMaterials.Lit(color, metallic, smoothness);

            private static Material Glow(Color color, float strength) =>
                RuntimeMaterials.Lit(color, .1f, .6f, strength);

            // Afareet/Pbr + procedural set; null (shader missing) falls
            // back to the Lit material at each call site.
            private static Material Pbr(string name, Color color, PbrSurface surface,
                float wetness, float metallic, float smoothness,
                Color emission, Vector2 tiling, float reflection) =>
                PbrMaterialFactory.Create(name, color, surface, wetness,
                    metallic, smoothness, emission, tiling, reflection);
        }

        // ------------------------------------------------------------------
        // Ground, sky, sun
        // ------------------------------------------------------------------

        private static void BuildGroundAndSky(BatchSet batches, Palette palette)
        {
            var floor = batches.For(palette.DesertFloor);
            floor.AddBox(new Vector3(0f, -.55f, 0f), new Vector3(760f, 1.1f, 640f),
                Quaternion.identity);
            // Raised plateau slab the monuments stand on, inside the loop.
            batches.For(palette.Plateau).AddBox(
                new Vector3(-5f, -.12f, 0f), new Vector3(230f, .36f, 170f),
                Quaternion.Euler(0f, 4f, 0f));

            // Dusk sky: stacked inward-facing bands (the runtime lit shader
            // has no vertex colours, so the gradient is geometry + emissive
            // materials). Radius stays inside the camera far plane (850).
            AddSkyBand(batches.For(palette.SkyHorizon), 620f, -6f, 46f);
            AddSkyBand(batches.For(palette.SkyMid), 620f, 46f, 130f);
            AddSkyBand(batches.For(palette.SkyUpper), 620f, 130f, 280f);
            AddSkyBand(batches.For(palette.SkyZenith), 620f, 280f, 560f);

            // Low sun disc in the west, aligned with the directional light.
            batches.For(palette.SunDisc).AddSphere(
                new Vector3(-560f, 62f, -120f), new Vector3(46f, 46f, 10f), 20, 10);

            // Flat dusk clouds: stretched low-poly ellipsoids.
            var cloud = batches.For(palette.Cloud);
            for (var i = 0; i < 12; i++)
            {
                var angle = i / 12f * Mathf.PI * 2f + Hash(i * 7 + 1) * .3f;
                var radius = 430f + Hash(i * 7 + 2) * 120f;
                var height = 120f + Hash(i * 7 + 3) * 150f;
                cloud.AddSphere(
                    new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius),
                    new Vector3(70f + Hash(i * 7 + 4) * 60f, 7f, 20f), 10, 5);
            }
        }

        private static void AddSkyBand(MeshBatch batch, float radius, float bottom, float top)
        {
            const int segments = 36;
            for (var i = 0; i < segments; i++)
            {
                var a0 = i / (float)segments * Mathf.PI * 2f;
                var a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                var p0 = new Vector3(Mathf.Cos(a0) * radius, bottom, Mathf.Sin(a0) * radius);
                var p1 = new Vector3(Mathf.Cos(a1) * radius, bottom, Mathf.Sin(a1) * radius);
                var p2 = new Vector3(Mathf.Cos(a1) * radius, top, Mathf.Sin(a1) * radius);
                var p3 = new Vector3(Mathf.Cos(a0) * radius, top, Mathf.Sin(a0) * radius);
                // Wound to face inward, toward the track.
                batch.AddQuad(p0, p1, p2, p3);
            }
        }

        // ------------------------------------------------------------------
        // Road ribbon, shoulders, paint, collision
        // ------------------------------------------------------------------

        private static void BuildRoad(
            BatchSet batches, Palette palette, Vector3[] route, Frame[] frames)
        {
            var asphalt = batches.For(palette.Asphalt);
            var shoulder = batches.For(palette.SandShoulder);
            var paint = batches.For(palette.RoadPaint);
            var goldLine = batches.For(palette.GoldGlow);

            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                // Cross-sections use the averaged frame at each sample, so
                // consecutive quads share edges and corners have no holes.
                RibbonQuad(asphalt, route, frames, i, j, -RoadHalfWidth, RoadHalfWidth, .14f);
                RibbonQuad(shoulder, route, frames, i, j,
                    -RoadHalfWidth - ShoulderWidth, -RoadHalfWidth, .07f);
                RibbonQuad(shoulder, route, frames, i, j,
                    RoadHalfWidth, RoadHalfWidth + ShoulderWidth, .07f);
                // Glowing gold edge lines pick the road out of the sand at dusk.
                RibbonQuad(goldLine, route, frames, i, j,
                    -RoadHalfWidth + .18f, -RoadHalfWidth + .48f, .17f);
                RibbonQuad(goldLine, route, frames, i, j,
                    RoadHalfWidth - .48f, RoadHalfWidth - .18f, .17f);

                // Centre dashes on alternate segments.
                if (i % 2 == 0)
                    RibbonQuad(paint, route, frames, i, j, -.16f, .16f, .17f);
            }

            // Chequered start strip across the road at waypoint 0.
            var dark = batches.For(palette.PaintDark);
            var start = route[0];
            var frame = frames[0];
            const int squares = 8;
            for (var s = 0; s < squares; s++)
            {
                var offset = -RoadHalfWidth + (s + .5f) * (RoadWidthMeters / squares);
                var center = start + frame.Right * offset + Vector3.up * .18f;
                var batch = s % 2 == 0 ? paint : dark;
                batch.AddBox(center,
                    new Vector3(RoadWidthMeters / squares, .04f, 2.4f),
                    Quaternion.LookRotation(frame.Forward));
            }
        }

        private static void RibbonQuad(
            MeshBatch batch, Vector3[] route, Frame[] frames,
            int i, int j, float leftOffset, float rightOffset, float height)
        {
            var a = route[i] + frames[i].Right * leftOffset + Vector3.up * height;
            var b = route[i] + frames[i].Right * rightOffset + Vector3.up * height;
            var c = route[j] + frames[j].Right * rightOffset + Vector3.up * height;
            var d = route[j] + frames[j].Right * leftOffset + Vector3.up * height;
            // Wound so the normal faces up (+Y) for a forward/right frame.
            batch.AddQuad(a, d, c, b);
        }

        private static void AddRoadCollision(Transform root, Vector3[] route, Frame[] frames)
        {
            // Same collision shape as CairoTrackBuilder: one static box per
            // segment, top flush with the asphalt ribbon.
            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                var direction = route[j] - route[i];
                var length = direction.magnitude;
                var collision = new GameObject("Giza Road Collision");
                collision.transform.SetParent(root, false);
                collision.transform.SetPositionAndRotation(
                    (route[i] + route[j]) * .5f,
                    Quaternion.LookRotation(direction.normalized));
                var collider = collision.AddComponent<BoxCollider>();
                collider.size = new Vector3(
                    RoadWidthMeters + ShoulderWidth * 2f, .28f, length + .6f);
                collider.center = Vector3.zero;
            }

            var ground = new GameObject("Giza Ground Collision");
            ground.transform.SetParent(root, false);
            ground.transform.position = new Vector3(0f, -.55f, 0f);
            var groundCollider = ground.AddComponent<BoxCollider>();
            groundCollider.size = new Vector3(760f, 1.1f, 640f);
        }

        // ------------------------------------------------------------------
        // Stone walls, reflector posts, chevron signs
        // ------------------------------------------------------------------

        private static void BuildWallsAndPosts(
            BatchSet batches, Palette palette, Vector3[] route, Frame[] frames,
            Transform root)
        {
            var wall = batches.For(palette.StoneWall);
            var cap = batches.For(palette.StoneLight);
            var rail = batches.For(palette.GuardrailMetal);
            var railStrip = batches.For(palette.GoldGlow);
            var reflector = batches.For(palette.AmberGlow);
            var chevronBoard = batches.For(palette.PaintDark);
            var chevronMark = batches.For(palette.AmberGlow);

            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                var turn = TurnSign(frames[i].Forward, frames[j].Forward);
                var curvature = 1f - Vector3.Dot(frames[i].Forward, frames[j].Forward);

                // Continuous dark-metal guardrail, both sides, every
                // segment. The collider box and the visible panel share
                // the same centre, thickness and height, so the collidable
                // face is exactly the visible face at |lateral| = 9.5 m.
                // The segment chord is pushed outward by its sagitta so
                // the face never dips inside 9.5 m on the inside of a
                // corner (exact at mid-segment, a few cm proud at joints).
                for (var side = -1; side <= 1; side += 2)
                {
                    var sideDir = (frames[i].Right + frames[j].Right).normalized * side;
                    var centerOffset = GuardrailFaceOffsetMeters + GuardrailThickness * .5f;
                    var a = route[i] + frames[i].Right * (side * centerOffset);
                    var b = route[j] + frames[j].Right * (side * centerOffset);
                    var routeMid = (route[i] + route[j]) * .5f;
                    var chordMid = (a + b) * .5f;
                    var push = centerOffset -
                               Vector3.Dot(chordMid - routeMid, sideDir);
                    if (push > 0f)
                    {
                        a += sideDir * push;
                        b += sideDir * push;
                    }
                    var mid = (a + b) * .5f;
                    var length = Vector3.Distance(a, b) + .35f;
                    var rotation = Quaternion.LookRotation((b - a).normalized);

                    // Panel (0..0.9 m) + top rail (0.9..1.02 m), same
                    // thickness, plus a glowing strip flush with the
                    // inner face so the barrier line reads at speed.
                    rail.AddBox(mid + Vector3.up * .45f,
                        new Vector3(GuardrailThickness, .9f, length), rotation);
                    rail.AddBox(mid + Vector3.up * .96f,
                        new Vector3(GuardrailThickness, .12f, length), rotation);
                    railStrip.AddBox(
                        mid - sideDir * (GuardrailThickness * .5f - .02f)
                            + Vector3.up * .72f,
                        new Vector3(.04f, .14f, length), rotation);
                    // Support posts behind the panel, never in the corridor.
                    if (i % 2 == 0)
                        rail.AddBox(
                            route[i] + frames[i].Right *
                                (side * (GuardrailFaceOffsetMeters + .45f))
                                + Vector3.up * .45f,
                            new Vector3(.16f, .9f, .16f),
                            Quaternion.LookRotation(frames[i].Forward));

                    var collision = new GameObject("Giza Guardrail Collision");
                    collision.transform.SetParent(root, false);
                    collision.transform.SetPositionAndRotation(
                        mid + Vector3.up * (GuardrailHeight * .5f), rotation);
                    collision.AddComponent<BoxCollider>().size =
                        new Vector3(GuardrailThickness, GuardrailHeight, length);
                }

                // Low ruined dry-stone wall behind the guardrail on the
                // outside of real corners (and flanking the start), with
                // gaps so it reads as plateau walling, not the barrier.
                var outside = turn >= 0f ? -1f : 1f;
                var wallHere = curvature > .0028f || i < 4 || i > route.Length - 5;
                if (wallHere && i % 7 != 6)
                {
                    var a = route[i] + frames[i].Right * (outside * WallOffset);
                    var b = route[j] + frames[j].Right * (outside * WallOffset);
                    var mid = (a + b) * .5f;
                    var length = Vector3.Distance(a, b) + .4f;
                    var rotation = Quaternion.LookRotation((b - a).normalized);
                    wall.AddBox(mid + Vector3.up * .45f,
                        new Vector3(.7f, .9f, length), rotation);
                    cap.AddBox(mid + Vector3.up * .98f,
                        new Vector3(.9f, .18f, length), rotation);

                    // Collider matches the visible union (cap width and
                    // full height), inner face at 10.3 m behind the rail.
                    var collision = new GameObject("Giza Wall Collision");
                    collision.transform.SetParent(root, false);
                    collision.transform.SetPositionAndRotation(
                        mid + Vector3.up * .535f, rotation);
                    collision.AddComponent<BoxCollider>().size =
                        new Vector3(.9f, 1.07f, length);
                }

                // Metal reflector posts behind the guardrail, both sides,
                // every fourth sample; reflector sits above the rail top.
                if (i % 4 == 0)
                {
                    for (var side = -1; side <= 1; side += 2)
                    {
                        var basePos = route[i] + frames[i].Right *
                            (side * (GuardrailFaceOffsetMeters + .55f));
                        rail.AddBox(basePos + Vector3.up * .65f,
                            new Vector3(.14f, 1.3f, .14f),
                            Quaternion.LookRotation(frames[i].Forward));
                        reflector.AddBox(basePos + Vector3.up * 1.36f,
                            new Vector3(.34f, .2f, .1f),
                            Quaternion.LookRotation(frames[i].Forward));
                    }
                }

                // Chevron sign behind the guardrail on the outside of
                // corners, facing oncoming traffic. Board inner edge sits
                // at 10.2 m; metal post, no wood track furniture.
                if (curvature > .0028f && i % 2 == 0)
                {
                    var signPos = route[i] + frames[i].Right *
                        (outside * (GuardrailFaceOffsetMeters + 2.2f));
                    var facing = Quaternion.LookRotation(-frames[i].Forward);
                    rail.AddBox(signPos + Vector3.up * .9f,
                        new Vector3(.16f, 1.8f, .16f), facing);
                    chevronBoard.AddBox(signPos + Vector3.up * 2.1f,
                        new Vector3(3f, 1.3f, .12f), facing);
                    // Two angled bars form the chevron arrow pointing into
                    // the turn (toward the inside of the corner).
                    var arrowYaw = outside > 0f ? 1f : -1f;
                    for (var bar = -1; bar <= 1; bar += 2)
                    {
                        var barCenter = signPos + Vector3.up * (2.1f + bar * .3f)
                            - frames[i].Forward * .1f;
                        chevronMark.AddBox(barCenter,
                            new Vector3(1.9f, .3f, .08f),
                            facing * Quaternion.Euler(0f, 0f, arrowYaw * bar * 32f));
                    }
                }
            }
        }

        private static float TurnSign(Vector3 from, Vector3 to) =>
            from.x * to.z - from.z * to.x;

        // ------------------------------------------------------------------
        // Landmarks: three pyramids + sphinx (original low-poly silhouettes)
        // ------------------------------------------------------------------

        private static void BuildLandmarks(BatchSet batches, Palette palette, Transform root)
        {
            AddPyramid(batches, palette, new Vector3(-42f, 0f, 16f), 66f, 42f, 18f, root);
            AddPyramid(batches, palette, new Vector3(18f, 0f, -16f), 50f, 32f, 18f, root);
            AddPyramid(batches, palette, new Vector3(-6f, 0f, 58f), 34f, 21f, 18f, root);
            AddSphinx(batches, palette, new Vector3(80f, 0f, -56f), 168f, root);

            // Causeway of stone slabs from the sphinx toward the start
            // straight, plus a pair of obelisks marking its end.
            var slab = batches.For(palette.StoneLight);
            for (var i = 0; i < 7; i++)
            {
                var t = i / 6f;
                var pos = Vector3.Lerp(new Vector3(74f, 0f, -70f),
                    new Vector3(52f, 0f, -96f), t);
                slab.AddBox(pos + Vector3.up * .12f, new Vector3(7f, .24f, 4.2f),
                    Quaternion.Euler(0f, 38f, 0f));
            }
            AddObelisk(batches, palette, new Vector3(44f, 0f, -92f), root);
            // Was (60, -100): only 9.4 m from the centreline, i.e. inside
            // the shoulder/guardrail corridor. Now ~14.4 m out, behind
            // the guardrail with its full 3.4 m base clear of the face.
            AddObelisk(batches, palette, new Vector3(62f, 0f, -94f), root);
        }

        private static void AddPyramid(
            BatchSet batches, Palette palette, Vector3 center,
            float baseSize, float height, float yawDegrees, Transform root)
        {
            // Stepped stone courses: stacked square frustums alternating two
            // sandstone shades, so the faces read as coursed masonry at dusk
            // instead of one flat triangle. Gold capstone on top.
            const int courses = 9;
            var light = batches.For(palette.StoneLight);
            var dark = batches.For(palette.StoneDark);
            for (var course = 0; course < courses; course++)
            {
                var bottomT = course / (float)courses;
                var topT = (course + 1) / (float)courses;
                var bottomSize = baseSize * (1f - bottomT * .92f);
                var topSize = baseSize * (1f - topT * .92f);
                var courseHeight = height / courses;
                var batch = course % 2 == 0 ? light : dark;
                batch.AddTaperedBox(
                    center + Vector3.up * (course * courseHeight),
                    bottomSize, bottomSize, topSize, topSize,
                    courseHeight + .05f, yawDegrees);
            }

            var capBase = baseSize * .08f;
            batches.For(palette.GoldGlow).AddPyramid(
                center + Vector3.up * height, capBase * 1.7f, height * .09f, yawDegrees);

            // Fallen casing blocks scattered at the foot.
            var rubble = batches.For(palette.Rock);
            for (var i = 0; i < 10; i++)
            {
                var angle = Hash((int)center.x * 31 + i * 17) * Mathf.PI * 2f;
                var distance = baseSize * (.55f + Hash(i * 13 + 5) * .18f);
                var size = 1.2f + Hash(i * 13 + 6) * 2f;
                rubble.AddBox(
                    center + new Vector3(Mathf.Cos(angle) * distance, size * .3f,
                        Mathf.Sin(angle) * distance),
                    new Vector3(size, size * .7f, size * .8f),
                    Quaternion.Euler(Hash(i) * 24f, Hash(i + 40) * 180f, Hash(i + 80) * 24f));
            }

            var collision = new GameObject("Giza Pyramid Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(
                center + Vector3.up * (height * .5f),
                Quaternion.Euler(0f, yawDegrees, 0f));
            // Footprint matches the visible base square exactly, so a car
            // meets collision at the stone face, not inside it.
            collision.AddComponent<BoxCollider>().size =
                new Vector3(baseSize, height, baseSize);
        }

        private static void AddSphinx(
            BatchSet batches, Palette palette, Vector3 center,
            float yawDegrees, Transform root)
        {
            // Original low-poly guardian statue: recumbent lion body, raised
            // head with flared headdress, forelegs stretched forward. Built
            // in local space (forward = +Z) then rotated as one batch group.
            var stone = batches.For(palette.StoneLight);
            var shade = batches.For(palette.StoneDark);
            var gold = batches.For(palette.GoldGlow);
            var rotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Vector3 Local(float x, float y, float z) =>
                center + rotation * new Vector3(x, y, z);
            Quaternion LocalRot(float pitch, float yaw, float roll) =>
                rotation * Quaternion.Euler(pitch, yaw, roll);

            // Plinth and body.
            shade.AddBox(Local(0f, .5f, 0f), new Vector3(11f, 1f, 30f), LocalRot(0f, 0f, 0f));
            stone.AddTaperedBoxAt(Local(0f, 1f, -3f), 8.4f, 19f, 6.4f, 15f, 4.6f, rotation);
            // Haunches and chest.
            stone.AddSphere(Local(-3.4f, 3.2f, -9.5f), new Vector3(2.6f, 2.8f, 4.2f), 8, 6);
            stone.AddSphere(Local(3.4f, 3.2f, -9.5f), new Vector3(2.6f, 2.8f, 4.2f), 8, 6);
            stone.AddTaperedBoxAt(Local(0f, 1f, 5.5f), 7.6f, 7f, 5.8f, 5.4f, 6.4f, rotation);
            // Forelegs and paws reaching forward.
            for (var side = -1; side <= 1; side += 2)
            {
                stone.AddBox(Local(side * 2.5f, 1.7f, 10.5f),
                    new Vector3(2.2f, 2.2f, 9f), LocalRot(0f, 0f, 0f));
                shade.AddBox(Local(side * 2.5f, 1.1f, 15.2f),
                    new Vector3(2.6f, 1.4f, 2.4f), LocalRot(0f, 0f, 0f));
                for (var toe = -1; toe <= 1; toe++)
                    shade.AddBox(Local(side * 2.5f + toe * .8f, .8f, 16.6f),
                        new Vector3(.55f, .8f, .9f), LocalRot(0f, 0f, 0f));
            }
            // Tail curling around the right haunch.
            shade.AddCylinderBetween(Local(4.4f, 2.6f, -11f), Local(5.2f, 1.2f, -6f),
                .55f, .4f, 6);
            shade.AddSphere(Local(5.2f, 1.2f, -5.4f), new Vector3(.7f, .7f, .9f), 6, 5);

            // Neck, head and flared striped headdress.
            stone.AddTaperedBoxAt(Local(0f, 6.8f, 6.2f), 4.6f, 4.4f, 3.6f, 3.6f, 3.4f, rotation);
            stone.AddBox(Local(0f, 11.2f, 6.6f), new Vector3(3.6f, 4.4f, 3.8f),
                LocalRot(0f, 0f, 0f));
            // Brow, nose and chin beard read at racing distance.
            shade.AddBox(Local(0f, 12.1f, 8.6f), new Vector3(3.2f, .7f, .5f),
                LocalRot(0f, 0f, 0f));
            stone.AddBox(Local(0f, 11.1f, 8.8f), new Vector3(.9f, 1.7f, .8f),
                LocalRot(0f, 0f, 0f));
            shade.AddBox(Local(0f, 9.2f, 8.3f), new Vector3(1.1f, 1.8f, .7f),
                LocalRot(8f, 0f, 0f));
            for (var side = -1; side <= 1; side += 2)
            {
                // Headdress wings sweeping down beside the face, alternating
                // stone shades for the striped effect.
                for (var stripe = 0; stripe < 3; stripe++)
                {
                    var batch = stripe % 2 == 0 ? stone : shade;
                    batch.AddBox(
                        Local(side * (2.4f + stripe * .55f), 10.6f - stripe * .8f, 5.6f),
                        new Vector3(1.5f, 5.6f - stripe * .7f, 4.6f),
                        LocalRot(0f, 0f, side * 14f));
                }
                stone.AddSphere(Local(side * 2.1f, 11.6f, 6.8f),
                    new Vector3(.55f, .9f, .7f), 6, 5);
            }
            // Crown band with a gold disc.
            shade.AddBox(Local(0f, 13.7f, 6.4f), new Vector3(4.4f, .9f, 4.4f),
                LocalRot(0f, 0f, 0f));
            gold.AddSphere(Local(0f, 14.6f, 7.6f), new Vector3(.85f, .85f, .35f), 10, 7);

            // Matches the visible extent: 11 m plinth width, paws reaching
            // z +17, plinth back at z -15, crown disc top at ~15.4 m.
            var collision = new GameObject("Giza Sphinx Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(
                center + rotation * new Vector3(0f, 7.5f, 1f), rotation);
            collision.AddComponent<BoxCollider>().size = new Vector3(11f, 15f, 32f);
        }

        private static void AddObelisk(
            BatchSet batches, Palette palette, Vector3 basePos, Transform root)
        {
            var stone = batches.For(palette.StoneDark);
            stone.AddBox(basePos + Vector3.up * .8f, new Vector3(3.4f, 1.6f, 3.4f),
                Quaternion.identity);
            stone.AddTaperedBox(basePos + Vector3.up * 1.6f,
                2.2f, 2.2f, 1.3f, 1.3f, 11f, 0f);
            batches.For(palette.GoldGlow).AddPyramid(
                basePos + Vector3.up * 12.6f, 1.9f, 1.7f, 0f);

            // Collider footprint matches the 3.4 m base block exactly.
            var collision = new GameObject("Giza Obelisk Collision");
            collision.transform.SetParent(root, false);
            collision.transform.position = basePos + Vector3.up * 6.3f;
            collision.AddComponent<BoxCollider>().size =
                new Vector3(3.4f, 12.6f, 3.4f);
        }

        // ------------------------------------------------------------------
        // Dunes, rocks, scrub
        // ------------------------------------------------------------------

        private static void BuildDunesRocksAndScrub(
            BatchSet batches, Palette palette, Vector3[] route, Frame[] frames)
        {
            var duneLight = batches.For(palette.DuneLight);
            var duneShade = batches.For(palette.DuneShade);

            // Dune field ringing the outside of the circuit: flattened,
            // offset-apex cones in two sand shades.
            for (var i = 0; i < route.Length; i += 2)
            {
                var outward = OutwardDirection(route[i]);
                var distance = 34f + Hash(i * 3 + 11) * 55f;
                var center = route[i] + outward * distance;
                var radius = 16f + Hash(i * 3 + 12) * 22f;
                var height = 4f + Hash(i * 3 + 13) * 8f;
                var batch = i % 4 == 0 ? duneLight : duneShade;
                batch.AddDune(center, radius, height, Hash(i * 3 + 14) * 360f);
            }
            // A few interior dunes in the empty plateau corners, clear of the
            // monuments and the road.
            duneShade.AddDune(new Vector3(-95f, 0f, -45f), 26f, 7f, 40f);
            // Interior dunes must keep their whole footprint behind the
            // guardrail: the previous (95, 30) r30 dune edge reached the
            // centreline and the (30, 78) r22 edge reached 4.6 m (on the
            // asphalt). These keep every edge >= 13 m from the centreline.
            duneLight.AddDune(new Vector3(84f, 0f, 20f), 20f, 8f, 130f);
            duneShade.AddDune(new Vector3(30f, 0f, 78f), 13f, 6f, 260f);
            duneLight.AddDune(new Vector3(-70f, 0f, 62f), 24f, 6.5f, 310f);

            // Scattered rocks and dry scrub tufts along both verges.
            var rock = batches.For(palette.Rock);
            var scrub = batches.For(palette.Scrub);
            for (var i = 0; i < route.Length; i++)
            {
                for (var side = -1; side <= 1; side += 2)
                {
                    var seed = i * 10 + (side > 0 ? 5 : 0);
                    if (Hash(seed + 1) > .45f)
                    {
                        var offset = RoadHalfWidth + ShoulderWidth + 2.5f + Hash(seed + 2) * 9f;
                        var pos = route[i] + frames[i].Right * (side * offset);
                        var size = .5f + Hash(seed + 3) * 1.3f;
                        rock.AddSphere(pos + Vector3.up * size * .35f,
                            new Vector3(size, size * .65f, size * .8f), 7, 5);
                    }
                    if (Hash(seed + 4) > .4f)
                    {
                        var offset = RoadHalfWidth + ShoulderWidth + 1.2f + Hash(seed + 5) * 7f;
                        var pos = route[i] + frames[i].Right * (side * offset);
                        var height = .7f + Hash(seed + 6) * .8f;
                        scrub.AddCylinderBetween(pos, pos + Vector3.up * height,
                            .55f, .08f, 6);
                    }
                }
            }
        }

        private static Vector3 OutwardDirection(Vector3 point)
        {
            var direction = new Vector3(point.x, 0f, point.z);
            return direction.sqrMagnitude < .01f
                ? Vector3.right
                : direction.normalized;
        }

        // ------------------------------------------------------------------
        // Palms, camels, souvenir stalls
        // ------------------------------------------------------------------

        private static void BuildPalmsCamelsAndStalls(
            BatchSet batches, Palette palette, Vector3[] route, Frame[] frames,
            Transform root)
        {
            // Palm clusters and rest stops at authored verge spots (sample
            // index + side), so dressing never lands on the racing surface
            // or inside a corner wall run.
            int[] palmSamples = { 2, 6, 14, 22, 30, 38, 46, 54, 62, 70, 78, 86, 92 };
            for (var k = 0; k < palmSamples.Length; k++)
            {
                var i = palmSamples[k];
                var side = k % 2 == 0 ? 1f : -1f;
                var clusterBase = route[i] +
                    frames[i].Right * (side * (RoadHalfWidth + ShoulderWidth + 5.5f));
                var palms = 2 + (int)(Hash(k * 19 + 1) * 3f);
                for (var p = 0; p < palms; p++)
                {
                    var pos = clusterBase
                        + frames[i].Forward * ((p - 1) * 4.5f + Hash(k * 19 + p) * 2f)
                        + frames[i].Right * (side * Hash(k * 19 + p + 8) * 4f);
                    AddPalm(batches, palette, pos, k * 31 + p * 7, root);
                }
            }

            // Souvenir stalls with camel rest stops beside them.
            int[] stallSamples = { 4, 18, 34, 50, 66, 82, 90 };
            for (var k = 0; k < stallSamples.Length; k++)
            {
                var i = stallSamples[k];
                var side = k % 2 == 0 ? -1f : 1f;
                var pos = route[i] +
                    frames[i].Right * (side * (RoadHalfWidth + ShoulderWidth + 6.5f));
                var facingRoad = Quaternion.LookRotation(-frames[i].Right * side);
                AddStall(batches, palette, pos, facingRoad, k, root);

                var camelPos = pos + frames[i].Forward * 7f
                    + frames[i].Right * (side * 2f);
                AddCamel(batches, palette, camelPos,
                    Quaternion.Euler(0f, Hash(k * 23 + 3) * 360f, 0f),
                    kneeling: k % 3 == 0, seed: k, root: root);
                if (k % 2 == 0)
                    AddCamel(batches, palette,
                        camelPos + frames[i].Forward * 5f,
                        Quaternion.Euler(0f, Hash(k * 23 + 9) * 360f, 0f),
                        kneeling: false, seed: k + 20, root: root);
            }
        }

        private static void AddPalm(
            BatchSet batches, Palette palette, Vector3 basePos, int seed,
            Transform root)
        {
            var trunk = batches.For(palette.PalmTrunk);
            var frond = batches.For(seed % 3 == 0 ? palette.PalmFrondDry : palette.PalmFrond);
            var height = 6.5f + Hash(seed + 1) * 3f;
            var leanAngle = Hash(seed + 2) * Mathf.PI * 2f;
            var lean = new Vector3(Mathf.Cos(leanAngle), 0f, Mathf.Sin(leanAngle))
                       * (1.2f + Hash(seed + 3) * 1.4f);

            // Three tapering trunk sections following the lean, with ring
            // bumps so it reads as a date palm, not a pole.
            var previous = basePos;
            for (var section = 1; section <= 3; section++)
            {
                var t = section / 3f;
                var point = basePos + lean * (t * t) + Vector3.up * (height * t);
                trunk.AddCylinderBetween(previous, point,
                    .34f - section * .05f, .30f - section * .05f, 7);
                trunk.AddSphere(point, new Vector3(.34f, .22f, .34f), 7, 5);
                previous = point;
            }

            var crown = previous;
            // Dates cluster under the crown.
            batches.For(palette.AmberGlow).AddSphere(
                crown + Vector3.down * .45f, new Vector3(.42f, .55f, .42f), 7, 5);

            const int fronds = 8;
            for (var f = 0; f < fronds; f++)
            {
                var yaw = f / (float)fronds * 360f + Hash(seed + f) * 24f;
                var droop = 38f + Hash(seed + f + 30) * 26f;
                var rotation = Quaternion.Euler(0f, yaw, 0f) *
                               Quaternion.Euler(droop, 0f, 0f);
                var length = 3.4f + Hash(seed + f + 50) * 1.1f;
                var center = crown + rotation * new Vector3(0f, 0f, length * .5f);
                frond.AddBox(center, new Vector3(.55f, .07f, length), rotation);
                // Drooping tip section.
                var tipRotation = Quaternion.Euler(0f, yaw, 0f) *
                                  Quaternion.Euler(droop + 34f, 0f, 0f);
                var tipBase = crown + rotation * new Vector3(0f, 0f, length);
                frond.AddBox(tipBase + tipRotation * new Vector3(0f, 0f, .8f),
                    new Vector3(.38f, .06f, 1.7f), tipRotation);
            }

            var collision = new GameObject("Giza Palm Collision");
            collision.transform.SetParent(root, false);
            collision.transform.position = basePos + Vector3.up * 2f;
            collision.AddComponent<BoxCollider>().size = new Vector3(.8f, 4f, .8f);
        }

        private static void AddCamel(
            BatchSet batches, Palette palette, Vector3 basePos,
            Quaternion rotation, bool kneeling, int seed, Transform root)
        {
            // Simple original low-poly dromedary prop (static dressing).
            var hide = batches.For(palette.CamelHide);
            var dark = batches.For(palette.CamelDark);
            var blanket = batches.For(seed % 2 == 0 ? palette.CanvasRed : palette.CanvasTeal);

            Vector3 Local(float x, float y, float z) =>
                basePos + rotation * new Vector3(x, y, z);
            Quaternion LocalRot(float pitch, float yaw, float roll) =>
                rotation * Quaternion.Euler(pitch, yaw, roll);

            var bodyY = kneeling ? 1.15f : 2.05f;
            hide.AddBox(Local(0f, bodyY, 0f), new Vector3(1.05f, 1.15f, 2.7f),
                LocalRot(0f, 0f, 0f));
            hide.AddSphere(Local(0f, bodyY, 1.25f), new Vector3(.52f, .55f, .6f), 8, 6);
            hide.AddSphere(Local(0f, bodyY, -1.25f), new Vector3(.55f, .58f, .62f), 8, 6);
            // Single hump with a patterned saddle blanket over it.
            hide.AddPyramidAt(Local(0f, bodyY + .45f, -.1f), 1.15f, .95f, rotation);
            blanket.AddBox(Local(0f, bodyY + .62f, -.1f),
                new Vector3(1.3f, .16f, 1.5f), LocalRot(0f, 0f, 0f));
            blanket.AddBox(Local(-.68f, bodyY + .25f, -.1f),
                new Vector3(.08f, .7f, 1.3f), LocalRot(0f, 0f, 0f));
            blanket.AddBox(Local(.68f, bodyY + .25f, -.1f),
                new Vector3(.08f, .7f, 1.3f), LocalRot(0f, 0f, 0f));

            // Upright S-neck and head.
            hide.AddCylinderBetween(Local(0f, bodyY + .3f, 1.35f),
                Local(0f, bodyY + 1.35f, 1.75f), .34f, .26f, 7);
            hide.AddCylinderBetween(Local(0f, bodyY + 1.35f, 1.75f),
                Local(0f, bodyY + 1.95f, 2.05f), .26f, .21f, 7);
            hide.AddBox(Local(0f, bodyY + 2.05f, 2.35f),
                new Vector3(.42f, .5f, .95f), LocalRot(14f, 0f, 0f));
            dark.AddBox(Local(0f, bodyY + 1.92f, 2.85f),
                new Vector3(.34f, .34f, .3f), LocalRot(14f, 0f, 0f));
            for (var side = -1; side <= 1; side += 2)
            {
                hide.AddPyramidAt(Local(side * .2f, bodyY + 2.3f, 2.05f),
                    .2f, .34f, rotation);
                dark.AddSphere(Local(side * .23f, bodyY + 2.14f, 2.42f),
                    new Vector3(.07f, .07f, .07f), 5, 4);
            }
            // Bridle tassel.
            batches.For(palette.GoldGlow).AddSphere(
                Local(0f, bodyY + 1.55f, 2.2f), new Vector3(.12f, .2f, .12f), 6, 5);

            if (kneeling)
            {
                // Folded legs tucked under the body.
                for (var side = -1; side <= 1; side += 2)
                {
                    hide.AddBox(Local(side * .55f, .35f, .85f),
                        new Vector3(.34f, .5f, 1.5f), LocalRot(0f, 0f, 0f));
                    hide.AddBox(Local(side * .55f, .35f, -.9f),
                        new Vector3(.36f, .55f, 1.4f), LocalRot(0f, 0f, 0f));
                }
            }
            else
            {
                for (var side = -1; side <= 1; side += 2)
                for (var end = -1; end <= 1; end += 2)
                {
                    var hip = Local(side * .38f, bodyY - .45f, end * 1.05f);
                    var knee = Local(side * .4f, .95f, end * 1.12f);
                    var foot = Local(side * .4f, .12f, end * 1.02f);
                    hide.AddCylinderBetween(hip, knee, .2f, .15f, 6);
                    hide.AddCylinderBetween(knee, foot, .15f, .12f, 6);
                    dark.AddBox(foot + Vector3.up * .06f,
                        new Vector3(.3f, .12f, .42f), LocalRot(0f, 0f, 0f));
                }
            }
            // Tail with a dark tuft.
            hide.AddCylinderBetween(Local(0f, bodyY + .35f, -1.7f),
                Local(0f, bodyY - .55f, -1.95f), .1f, .07f, 5);
            dark.AddSphere(Local(0f, bodyY - .7f, -1.98f),
                new Vector3(.14f, .24f, .14f), 6, 5);

            // Collidable prop behind the guardrail: box covers the full
            // visible extent (tail z -2 to muzzle z +3, blanket width).
            var collision = new GameObject("Giza Camel Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(
                Local(0f, 1.5f, .5f), rotation);
            collision.AddComponent<BoxCollider>().size =
                new Vector3(1.5f, 3f, 5f);
        }

        private static void AddStall(
            BatchSet batches, Palette palette, Vector3 basePos,
            Quaternion facing, int seed, Transform root)
        {
            // Souvenir stall: counter, striped pitched canopy, crates, clay
            // jars, rug and hanging lanterns. Local +Z faces the road.
            var wood = batches.For(palette.StallWood);
            var cream = batches.For(palette.CanvasCream);
            var stripe = batches.For(seed % 2 == 0 ? palette.CanvasRed : palette.CanvasTeal);
            var clay = batches.For(palette.Clay);
            var lantern = batches.For(palette.AmberGlow);

            Vector3 Local(float x, float y, float z) =>
                basePos + facing * new Vector3(x, y, z);
            Quaternion LocalRot(float pitch, float yaw, float roll) =>
                facing * Quaternion.Euler(pitch, yaw, roll);

            // Rug and counter with goods.
            stripe.AddBox(Local(0f, .06f, 1.6f), new Vector3(5.6f, .1f, 3.4f),
                LocalRot(0f, 0f, 0f));
            wood.AddBox(Local(0f, .85f, .4f), new Vector3(5f, 1.5f, 1.6f),
                LocalRot(0f, 0f, 0f));
            wood.AddBox(Local(0f, 1.68f, .4f), new Vector3(5.3f, .16f, 1.9f),
                LocalRot(0f, 0f, 0f));
            for (var i = 0; i < 5; i++)
            {
                var x = -1.9f + i * .95f;
                // Miniature pyramid souvenirs and jars on the counter.
                if (i % 2 == 0)
                    batches.For(palette.StoneLight).AddPyramidAt(
                        Local(x, 1.76f, .55f), .62f, .55f, facing);
                else
                    clay.AddSphere(Local(x, 2.05f, .55f),
                        new Vector3(.3f, .38f, .3f), 8, 6);
            }

            // Corner posts and striped pitched canopy.
            for (var sx = -1; sx <= 1; sx += 2)
            for (var sz = -1; sz <= 1; sz += 2)
                wood.AddBox(Local(sx * 2.7f, 1.9f, sz * 1.5f),
                    new Vector3(.18f, 3.8f, .18f), LocalRot(0f, 0f, 0f));
            for (var panel = 0; panel < 6; panel++)
            {
                var x = -2.75f + panel * 1.1f;
                var batch = panel % 2 == 0 ? stripe : cream;
                batch.AddBox(Local(x, 4.15f, .82f), new Vector3(1.12f, .09f, 2.1f),
                    LocalRot(26f, 0f, 0f));
                batch.AddBox(Local(x, 4.15f, -.82f), new Vector3(1.12f, .09f, 2.1f),
                    LocalRot(-26f, 0f, 0f));
            }
            wood.AddBox(Local(0f, 4.62f, 0f), new Vector3(6f, .18f, .24f),
                LocalRot(0f, 0f, 0f));

            // Hanging lanterns along the front edge.
            for (var i = 0; i < 4; i++)
            {
                var x = -2.25f + i * 1.5f;
                wood.AddBox(Local(x, 3.55f, 1.62f), new Vector3(.05f, .5f, .05f),
                    LocalRot(0f, 0f, 0f));
                lantern.AddSphere(Local(x, 3.15f, 1.62f),
                    new Vector3(.2f, .26f, .2f), 8, 6);
            }

            // Crates and amphora jars beside the counter.
            for (var i = 0; i < 3; i++)
            {
                wood.AddBox(Local(-3.4f, .45f + (i == 2 ? .9f : 0f),
                        -.6f + (i % 2) * 1.1f),
                    new Vector3(.95f, .9f, .95f), LocalRot(0f, i * 17f, 0f));
                var jarPos = Local(3.4f, 0f, -.7f + i * .85f);
                clay.AddSphere(jarPos + Vector3.up * .62f,
                    new Vector3(.42f, .62f, .42f), 9, 7);
                clay.AddCylinderBetween(jarPos + Vector3.up * 1.05f,
                    jarPos + Vector3.up * 1.45f, .2f, .3f, 8);
            }

            // Collider covers the full visible footprint: crates/jars at
            // x +/-3.9, rug front at z +3.3, canopy back at z -1.8. The
            // stall centre sits at |lateral| 16 m, so the front face is
            // at 12.7 m, behind the guardrail.
            var collision = new GameObject("Giza Stall Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(
                basePos + facing * new Vector3(0f, 1.9f, .76f), facing);
            collision.AddComponent<BoxCollider>().size =
                new Vector3(7.8f, 3.8f, 5.1f);
        }

        // ------------------------------------------------------------------
        // Checkpoint gates + start/finish gantry
        // ------------------------------------------------------------------

        private static void BuildCheckpointGates(
            BatchSet batches, Palette palette, Vector3[] route, Frame[] frames,
            Transform root)
        {
            // Visual gates every 12 waypoints. The ordered checkpoint
            // triggers themselves are built by RaceCheckpointRuntimeBuilder
            // (via RaceDirector.Configure) from the same waypoint list.
            var stone = batches.For(palette.StoneDark);
            var cap = batches.For(palette.StoneLight);
            var banner = batches.For(palette.TealGlow);
            var gold = batches.For(palette.GoldGlow);
            var step = route.Length / VisualCheckpointGateCount;

            for (var gate = 1; gate < VisualCheckpointGateCount; gate++)
            {
                var i = gate * step;
                var rotation = Quaternion.LookRotation(frames[i].Forward);
                for (var side = -1; side <= 1; side += 2)
                {
                    // Pylon centre at 10.7 m: its 1.7 m base inner face
                    // (9.85 m) sits behind the guardrail back (9.8 m).
                    // Previously at 8.3 m with the face at 7.45 m, inside
                    // the shoulder.
                    var pylonBase = route[i] + frames[i].Right *
                        (side * (GuardrailFaceOffsetMeters + 1.2f));
                    stone.AddTaperedBoxAt(pylonBase, 1.7f, 1.7f, 1.15f, 1.15f,
                        6.4f, rotation);
                    cap.AddBox(pylonBase + Vector3.up * 6.55f,
                        new Vector3(1.7f, .35f, 1.7f), rotation);
                    gold.AddPyramidAt(pylonBase + Vector3.up * 6.72f, 1.25f, .9f,
                        rotation);
                    banner.AddBox(pylonBase + Vector3.up * 4.6f
                            - frames[i].Right * (side * .92f),
                        new Vector3(.1f, 2.6f, .85f), rotation);

                    var collision = new GameObject("Giza Checkpoint Pylon Collision");
                    collision.transform.SetParent(root, false);
                    collision.transform.SetPositionAndRotation(
                        pylonBase + Vector3.up * 3.36f, rotation);
                    collision.AddComponent<BoxCollider>().size =
                        new Vector3(1.7f, 6.72f, 1.7f);
                }
                // Lintel spanning pylon centre to pylon centre, with a
                // glowing teal band drivers can spot early. Overhead only:
                // soffit at ~6.6 m, clear of car and camera.
                cap.AddBox(route[i] + Vector3.up * 6.9f,
                    new Vector3((GuardrailFaceOffsetMeters + 1.2f) * 2f, .55f, .8f),
                    rotation);
                banner.AddBox(route[i] + Vector3.up * 6.45f,
                    new Vector3(RoadWidthMeters + 2.6f, .34f, .5f), rotation);
            }
        }

        private static void BuildStartGantry(
            BatchSet batches, Palette palette, Vector3 start, Frame frame,
            Transform root)
        {
            var stone = batches.For(palette.StoneLight);
            var shade = batches.For(palette.StoneDark);
            var gold = batches.For(palette.GoldGlow);
            var teal = batches.For(palette.TealGlow);
            var red = batches.For(palette.CanvasRed);
            var cream = batches.For(palette.CanvasCream);
            var rotation = Quaternion.LookRotation(frame.Forward);

            for (var side = -1; side <= 1; side += 2)
            {
                // Pylon centre at 11.6 m: the 3.6 m base block inner face
                // (9.8 m) is flush with the guardrail back. Previously at
                // 9.2 m with the face at 7.4 m, inside the shoulder.
                var pylonBase = start + frame.Right *
                    (side * (GuardrailFaceOffsetMeters + 2.1f));
                shade.AddBox(pylonBase + Vector3.up * .6f,
                    new Vector3(3.6f, 1.2f, 3.6f), rotation);
                stone.AddTaperedBoxAt(pylonBase + Vector3.up * 1.2f,
                    2.7f, 2.7f, 1.8f, 1.8f, 8.2f, rotation);
                // Glowing hieroglyph-style bands up the pylon face.
                for (var band = 0; band < 3; band++)
                    teal.AddBox(pylonBase + Vector3.up * (3f + band * 2.1f)
                            - frame.Right * (side * 1.18f),
                        new Vector3(.1f, .5f, 1.5f), rotation);
                gold.AddPyramidAt(pylonBase + Vector3.up * 9.4f, 2.2f, 1.6f, rotation);

                var collision = new GameObject("Giza Gantry Pylon Collision");
                collision.transform.SetParent(root, false);
                collision.transform.SetPositionAndRotation(
                    pylonBase + Vector3.up * 4.7f, rotation);
                collision.AddComponent<BoxCollider>().size =
                    new Vector3(3.6f, 9.4f, 3.6f);

                // Flanking obelisk outside each pylon.
                AddObelisk(batches, palette,
                    start + frame.Right * (side * (RoadHalfWidth + 7.5f))
                    - frame.Forward * 3f, root);
            }

            // Main beam (pylon centre to pylon centre), striped banner
            // and hanging lanterns, all overhead.
            stone.AddBox(start + Vector3.up * 9.1f,
                new Vector3((GuardrailFaceOffsetMeters + 2.1f) * 2f, 1f, 1.1f),
                rotation);
            gold.AddBox(start + Vector3.up * 9.85f,
                new Vector3(RoadWidthMeters + 5f, .4f, .7f), rotation);
            for (var panel = 0; panel < 9; panel++)
            {
                var offset = -RoadHalfWidth + (panel + .5f) * (RoadWidthMeters / 9f);
                var batch = panel % 2 == 0 ? red : cream;
                batch.AddBox(start + frame.Right * offset + Vector3.up * 8.15f,
                    new Vector3(RoadWidthMeters / 9f, .95f, .16f), rotation);
            }
            teal.AddBox(start + Vector3.up * 8.15f,
                new Vector3(4.6f, .62f, .24f), rotation);
            for (var i = 0; i < 6; i++)
            {
                var offset = -6.25f + i * 2.5f;
                batches.For(palette.AmberGlow).AddSphere(
                    start + frame.Right * offset + Vector3.up * 7.35f,
                    new Vector3(.26f, .34f, .26f), 8, 6);
            }
        }

        // ------------------------------------------------------------------
        // Batched static geometry: one mesh/renderer per material.
        // Flat-shaded, authored in world space under an identity root, so
        // the whole stage is a couple of dozen draw calls and never moves.
        // ------------------------------------------------------------------

        private sealed class BatchSet
        {
            private readonly Dictionary<Material, MeshBatch> batches =
                new Dictionary<Material, MeshBatch>();
            private InstancedPropCollector props;
            private HashSet<Material> instancedBoxes;
            private HashSet<Material> instancedCylinders;
            private HashSet<Material> instancedSpheres;

            public void EnableInstancing(InstancedPropCollector collector,
                Material[] boxMaterials, Material[] cylinderMaterials,
                Material[] sphereMaterials)
            {
                props = collector;
                instancedBoxes = new HashSet<Material>(boxMaterials);
                instancedCylinders = new HashSet<Material>(cylinderMaterials);
                instancedSpheres = new HashSet<Material>(sphereMaterials);
            }

            public MeshBatch For(Material material)
            {
                if (!batches.TryGetValue(material, out var batch))
                {
                    batch = new MeshBatch(material, props,
                        instancedBoxes != null && instancedBoxes.Contains(material),
                        instancedCylinders != null && instancedCylinders.Contains(material),
                        instancedSpheres != null && instancedSpheres.Contains(material));
                    batches.Add(material, batch);
                }
                return batch;
            }

            public (int Renderers, int Triangles) Flush(Transform root)
            {
                var renderers = 0;
                var triangles = 0;
                foreach (var batch in batches.Values)
                {
                    triangles += batch.Flush(root);
                    renderers++;
                }
                return (renderers, triangles);
            }
        }

        private sealed class MeshBatch
        {
            private readonly Material material;
            private readonly InstancedPropCollector props;
            private readonly bool instanceBoxes;
            private readonly bool instanceCylinders;
            private readonly bool instanceSpheres;
            private readonly List<Vector3> vertices = new List<Vector3>(4096);
            private readonly List<Vector3> normals = new List<Vector3>(4096);
            private readonly List<Vector2> uvs = new List<Vector2>(4096);
            private readonly List<int> triangles = new List<int>(8192);

            public MeshBatch(Material material, InstancedPropCollector props = null,
                bool instanceBoxes = false, bool instanceCylinders = false,
                bool instanceSpheres = false)
            {
                this.material = material;
                this.props = props;
                this.instanceBoxes = instanceBoxes;
                this.instanceCylinders = instanceCylinders;
                this.instanceSpheres = instanceSpheres;
            }

            public int Flush(Transform root)
            {
                if (triangles.Count == 0) return 0;
                var mesh = new Mesh { name = $"Giza Batch {material.name}" };
                if (vertices.Count > 65535)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.RecalculateTangents();
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();

                var obj = new GameObject($"Giza Batch {material.name}");
                obj.transform.SetParent(root, false);
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                return triangles.Count / 3;
            }

            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                var start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (var i = 0; i < 4; i++) normals.Add(normal);
                // World-planar UVs so PBR road/sand gets texture detail.
                uvs.Add(PlanarUv(a, normal)); uvs.Add(PlanarUv(b, normal));
                uvs.Add(PlanarUv(c, normal)); uvs.Add(PlanarUv(d, normal));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                var start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                uvs.Add(PlanarUv(a, normal)); uvs.Add(PlanarUv(b, normal));
                uvs.Add(PlanarUv(c, normal));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }

            private static Vector2 PlanarUv(Vector3 p, Vector3 normal)
            {
                const float scale = 0.25f; // one texture tile per 4 m
                var ax = Mathf.Abs(normal.x);
                var ay = Mathf.Abs(normal.y);
                var az = Mathf.Abs(normal.z);
                if (ay >= ax && ay >= az) return new Vector2(p.x, p.z) * scale;
                if (az >= ax) return new Vector2(p.x, p.y) * scale;
                return new Vector2(p.z, p.y) * scale;
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rotation)
            {
                if (instanceBoxes && props != null &&
                    props.TryAddBox(material, center, size, rotation))
                    return;
                var hx = size.x * .5f;
                var hy = size.y * .5f;
                var hz = size.z * .5f;
                Vector3 Corner(float x, float y, float z) =>
                    center + rotation * new Vector3(x, y, z);

                var p000 = Corner(-hx, -hy, -hz);
                var p100 = Corner(hx, -hy, -hz);
                var p110 = Corner(hx, hy, -hz);
                var p010 = Corner(-hx, hy, -hz);
                var p001 = Corner(-hx, -hy, hz);
                var p101 = Corner(hx, -hy, hz);
                var p111 = Corner(hx, hy, hz);
                var p011 = Corner(-hx, hy, hz);

                AddQuad(p001, p101, p111, p011); // front (+Z)
                AddQuad(p100, p000, p010, p110); // back (-Z)
                AddQuad(p101, p100, p110, p111); // right (+X)
                AddQuad(p000, p001, p011, p010); // left (-X)
                AddQuad(p011, p111, p110, p010); // top (+Y)
                AddQuad(p000, p100, p101, p001); // bottom (-Y)
            }

            /// <summary>Box frustum standing on <paramref name="baseCenter"/>.</summary>
            public void AddTaperedBox(
                Vector3 baseCenter, float bottomWidth, float bottomDepth,
                float topWidth, float topDepth, float height, float yawDegrees) =>
                AddTaperedBoxAt(baseCenter, bottomWidth, bottomDepth,
                    topWidth, topDepth, height, Quaternion.Euler(0f, yawDegrees, 0f));

            public void AddTaperedBoxAt(
                Vector3 baseCenter, float bottomWidth, float bottomDepth,
                float topWidth, float topDepth, float height, Quaternion rotation)
            {
                Vector3 Corner(float x, float y, float z) =>
                    baseCenter + rotation * new Vector3(x, y, z);

                var bw = bottomWidth * .5f;
                var bd = bottomDepth * .5f;
                var tw = topWidth * .5f;
                var td = topDepth * .5f;
                var b0 = Corner(-bw, 0f, -bd);
                var b1 = Corner(bw, 0f, -bd);
                var b2 = Corner(bw, 0f, bd);
                var b3 = Corner(-bw, 0f, bd);
                var t0 = Corner(-tw, height, -td);
                var t1 = Corner(tw, height, -td);
                var t2 = Corner(tw, height, td);
                var t3 = Corner(-tw, height, td);

                AddQuad(b3, b2, t2, t3);
                AddQuad(b1, b0, t0, t1);
                AddQuad(b2, b1, t1, t2);
                AddQuad(b0, b3, t3, t0);
                AddQuad(t3, t2, t1, t0);
            }

            public void AddPyramid(
                Vector3 baseCenter, float baseSize, float height, float yawDegrees) =>
                AddPyramidAt(baseCenter, baseSize, height,
                    Quaternion.Euler(0f, yawDegrees, 0f));

            public void AddPyramidAt(
                Vector3 baseCenter, float baseSize, float height, Quaternion rotation)
            {
                var half = baseSize * .5f;
                Vector3 Corner(float x, float z) =>
                    baseCenter + rotation * new Vector3(x, 0f, z);
                var apex = baseCenter + rotation * new Vector3(0f, height, 0f);
                var c0 = Corner(-half, -half);
                var c1 = Corner(half, -half);
                var c2 = Corner(half, half);
                var c3 = Corner(-half, half);
                AddTriangle(c3, c2, apex);
                AddTriangle(c1, c0, apex);
                AddTriangle(c2, c1, apex);
                AddTriangle(c0, c3, apex);
            }

            /// <summary>Flattened dune: ring skirt rising to an offset crest.</summary>
            public void AddDune(Vector3 center, float radius, float height, float yawDegrees)
            {
                const int segments = 12;
                var rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                var crest = center + rotation * new Vector3(radius * .22f, height, 0f);
                for (var i = 0; i < segments; i++)
                {
                    var a0 = i / (float)segments * Mathf.PI * 2f;
                    var a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                    // Elliptical footprint, longer along local X.
                    var p0 = center + rotation * new Vector3(
                        Mathf.Cos(a0) * radius, -.2f, Mathf.Sin(a0) * radius * .62f);
                    var p1 = center + rotation * new Vector3(
                        Mathf.Cos(a1) * radius, -.2f, Mathf.Sin(a1) * radius * .62f);
                    var mid0 = Vector3.Lerp(p0, crest, .55f) + Vector3.up * height * .18f;
                    var mid1 = Vector3.Lerp(p1, crest, .55f) + Vector3.up * height * .18f;
                    AddQuad(p1, p0, mid0, mid1);
                    AddTriangle(mid1, mid0, crest);
                }
            }

            public void AddCylinderBetween(
                Vector3 from, Vector3 to, float radiusFrom, float radiusTo, int segments)
            {
                if (instanceCylinders && props != null &&
                    props.TryAddCylinder(material, from, to,
                        (radiusFrom + radiusTo) * 0.5f))
                    return;
                var axis = (to - from).normalized;
                var helper = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > .9f
                    ? Vector3.right
                    : Vector3.up;
                var side = Vector3.Cross(axis, helper).normalized;
                var up = Vector3.Cross(side, axis).normalized;
                for (var i = 0; i < segments; i++)
                {
                    var a0 = i / (float)segments * Mathf.PI * 2f;
                    var a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                    var d0 = side * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                    var d1 = side * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                    AddQuad(from + d1 * radiusFrom, from + d0 * radiusFrom,
                        to + d0 * radiusTo, to + d1 * radiusTo);
                }
            }

            public void AddSphere(Vector3 center, Vector3 radii, int segments, int rings)
            {
                if (instanceSpheres && props != null &&
                    props.TryAddSphere(material, center, radii))
                    return;
                for (var ring = 0; ring < rings; ring++)
                {
                    var v0 = ring / (float)rings * Mathf.PI;
                    var v1 = (ring + 1) / (float)rings * Mathf.PI;
                    for (var i = 0; i < segments; i++)
                    {
                        var a0 = i / (float)segments * Mathf.PI * 2f;
                        var a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                        var p00 = SpherePoint(center, radii, a0, v0);
                        var p10 = SpherePoint(center, radii, a1, v0);
                        var p11 = SpherePoint(center, radii, a1, v1);
                        var p01 = SpherePoint(center, radii, a0, v1);
                        AddQuad(p00, p10, p11, p01);
                    }
                }
            }

            private static Vector3 SpherePoint(
                Vector3 center, Vector3 radii, float azimuth, float polar) =>
                center + new Vector3(
                    Mathf.Sin(polar) * Mathf.Cos(azimuth) * radii.x,
                    Mathf.Cos(polar) * radii.y,
                    Mathf.Sin(polar) * Mathf.Sin(azimuth) * radii.z);
        }
    }
}
