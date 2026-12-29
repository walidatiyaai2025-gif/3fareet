using System;
using System.Collections.Generic;
using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.World.Stages
{
    /// <summary>
    /// Immutable description of the Downtown stage, mirroring
    /// NileCornicheStageDefinition / GizaStageDefinition: a stable string id,
    /// display names, and the numbers a stage-select / career node needs.
    /// Registration itself lives in Afareet.Progression.StageRegistry
    /// (id "downtown", builder Afareet.World.Stages.DowntownStage); nothing
    /// in this file edits shared bootstrap/career/HUD code.
    /// </summary>
    public readonly struct DowntownStageDefinition
    {
        public DowntownStageDefinition(
            string id,
            string arabicName,
            string englishName,
            int difficulty,
            int rivalCount,
            int waypointCount,
            int checkpointGateCount,
            float roadWidthMeters,
            float routeLengthMeters)
        {
            Id = id;
            ArabicName = arabicName;
            EnglishName = englishName;
            Difficulty = difficulty;
            RivalCount = rivalCount;
            WaypointCount = waypointCount;
            CheckpointGateCount = checkpointGateCount;
            RoadWidthMeters = roadWidthMeters;
            RouteLengthMeters = routeLengthMeters;
        }

        public string Id { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        public int Difficulty { get; }
        public int RivalCount { get; }
        public int WaypointCount { get; }
        public int CheckpointGateCount { get; }
        public float RoadWidthMeters { get; }
        public float RouteLengthMeters { get; }
    }

    /// <summary>
    /// Stage: وسط البلد (Downtown Cairo), difficulty 3.
    ///
    /// A full-3D authored procedural night circuit through a dense original
    /// downtown: continuous Belle-Epoque-inspired facades with lit windows,
    /// balconies, shutters and roof clutter on both sides of every street;
    /// embedded tram rails with sleepers, catenary poles and wires; cafe
    /// awnings, tables, chairs and umbrellas on the sidewalks behind the
    /// guardrail; invented Arabic shop signage (neon blade signs and
    /// calligraphy-stroke boards, names in <see cref="ShopNames"/>); parked
    /// cars behind the guardrail; warm street lamps; and a central plaza with a
    /// fountain inside the loop. The route is a technical street rectangle:
    /// a fast southern start straight, a kinked eastern tram avenue, a
    /// dipping northern street, and a dog-leg western return, with four
    /// tight ~90-degree city corners smoothed by the spline.
    ///
    /// Integration contract (existing public APIs only):
    ///  - <see cref="Build"/> returns the same <see cref="TrackRuntime"/>
    ///    shape as CairoTrackBuilder.Build, with waypoints named
    ///    "Waypoint 00".."Waypoint 65" in race order so the self-installing
    ///    traffic/spectacle/guidance passes find the route, waypoint 0 on
    ///    the start/finish line facing race direction (east), and a 14 m
    ///    road so RaceDirector's boundary half-width (7 m), ordered
    ///    checkpoint triggers, TrackRuntime.GridPosition rival grid and
    ///    AiRacer.Configure(waypoints, index) work unchanged. Painted grid
    ///    slots behind the start line match GridPosition's offsets.
    ///  - Visual checkpoint gates stand on every 6th waypoint (11 gates,
    ///    index 0 = start/finish gantry); the ordered race checkpoints
    ///    themselves are built by RaceDirector as usual.
    ///  - Ambient traffic comes from the existing traffic pass reusing
    ///    those waypoints (registry trafficDensity 1.30 for this stage);
    ///    the parked cars authored here sit at lateral +/-11.25 m behind
    ///    the guardrail (Q1 standard below). If the traffic pass also
    ///    parks cars at its usual lateral, the coordinator should disable
    ///    its parked set for this stage to avoid overlap (see
    ///    REGISTRATION.md).
    ///  - Q1 track-surface standard (NFS instructions §2): 14 m drivable
    ///    asphalt (half-width 7 m), a 2.5 m non-collidable rumble shoulder
    ///    each side supported by the road collider, then a continuous
    ///    dark-metal guardrail on a concrete plinth whose inner face is
    ///    exactly |lateral| 9.5 m (trimmed-miter chords, so the face never
    ///    dips inside 9.5 m on corners) with a collider matching the
    ///    visible panel. Every ground prop stands behind the guardrail
    ///    back (9.8 m) by full footprint, clearance-checked against the
    ///    centreline polyline; solid props carry exact-extent colliders,
    ///    small posts/signs are decorative behind the rail.
    ///  - Practical lights: 7 warm vertex-rendered point lights, inside
    ///    the CairoNightLightingPolicy budget (Low tier caps enabled
    ///    practicals at 8); the lighting pass re-budgets them.
    ///
    /// All geometry is original and procedural; shop names are invented.
    /// Static scenery is merged into one mesh per material (~48 materials,
    /// so ~48 draw calls for all static scenery, shadow-casting off);
    /// the only per-frame work is the night-atmosphere re-apply, which is
    /// allocation-free after its one-time camera/light lookup.
    /// Route: 66 waypoints, ~576 m, max per-sample turn ~30 degrees,
    /// minimum non-neighbour centreline separation ~19.4 m (road is 14 m),
    /// validated by an offline replica of SampleRoute().
    /// </summary>
    public static class DowntownStage
    {
        public const string StageId = "downtown";
        public const string ArabicName = "وسط البلد";
        public const string EnglishName = "Downtown Cairo";
        public const int Difficulty = 3;
        public const int RivalCount = 3;
        public const float RoadWidth = 14f;
        public const int SamplesPerControlPoint = 3;
        public const int CheckpointGateEvery = 6;
        public const int PracticalLightCount = 7;

        // Q1 track-surface standard (see class summary). Prop laterals
        // are centre offsets; each prop's full footprint extent stays
        // behind GuardrailOuterOffsetMeters, enforced at build time by
        // clearance checks against the centreline polyline.
        public const float ShoulderWidthMeters = 2.5f;
        public const float GuardrailFaceOffsetMeters =
            RoadWidth * 0.5f + ShoulderWidthMeters; // 9.5 m
        public const float GuardrailThicknessMeters = 0.3f;
        public const float GuardrailHeightMeters = 1.02f;
        public const float GuardrailOuterOffsetMeters =
            GuardrailFaceOffsetMeters + GuardrailThicknessMeters; // 9.8 m
        // Road collision slab supports drivable asphalt + both shoulders
        // up to the guardrail back; its top matches the asphalt surface.
        public const float RoadCollisionWidthMeters =
            GuardrailOuterOffsetMeters * 2f; // 19.6 m
        public const float ReflectorPostLateralMeters = 10.15f;
        public const float CafeLateralMeters = 11.2f;
        public const float CafeHedgeLateralMeters = 12.15f;
        public const float TreePlanterLateralMeters = 11.3f;
        public const float KioskLateralMeters = 11.3f;
        public const float LampLateralMeters = 11.6f;
        public const float CatenaryPoleLateralMeters = 11.6f;
        public const float ChevronLateralMeters = 11.3f;
        public const float GatePylonLateralMeters = 10.6f;
        public const float GantryTowerLateralMeters = 10.7f;
        public const float ParkedCarLateralMeters = 11.25f;
        public const float TramShelterLateralMeters = 11.6f;
        // Lowest overhead banner soffits above the road surface.
        public const float CheckpointBannerBottomMeters = 5.45f;
        public const float StartBannerBottomMeters = 5.775f;

        private const float RoadSurfaceY = 0.20f;
        private const float SidewalkY = 0.30f;

        /// <summary>
        /// Invented original shop/cafe names shown on the neon signage
        /// boards (rendered as calligraphy-stroke geometry; the strings
        /// are exposed for HUD/localization use). No real businesses.
        /// </summary>
        public static readonly string[] ShopNames =
        {
            "قهوة ليل المدينة",
            "مطعم دار السلامة",
            "حلواني قمر النيل",
            "كشري أبو العز",
            "مكتبة نور الهدى",
            "صيدلية الشفاء",
            "محل عطور الياسمين",
            "سينما النجوم",
            "فندق برج القاهرة الصغير",
            "مخبز الحارة",
            "قهوة الرصيف",
            "بوتيك الأناقة"
        };

        // Authored loop, counter-clockwise seen from above (+X east,
        // +Z north). Start/finish on the southern straight heading east;
        // eastern tram avenue heading north with two kinks; northern
        // street heading west with a southward dip; western return
        // heading south through two dog-legs; tight SW corner back onto
        // the start straight.
        private static readonly Vector3[] ControlPointData =
        {
            new(-44.8f, 0f, -73.9f),  // 00 start/finish, south straight
            new(-17.9f, 0f, -77.3f),  // 01 south straight
            new(11.2f, 0f, -72.8f),   // 02 south straight gentle left
            new(40.3f, 0f, -77.3f),   // 03 south straight gentle right
            new(58.2f, 0f, -68.3f),   // 04 SE corner entry
            new(70.6f, 0f, -52.6f),   // 05 SE corner, onto tram avenue
            new(76.2f, 0f, -25.8f),   // 06 tram avenue heading north
            new(69.4f, 0f, -1.1f),    // 07 avenue kink left
            new(73.9f, 0f, 23.5f),    // 08 avenue kink right
            new(65.0f, 0f, 48.2f),    // 09 avenue chicane left
            new(68.3f, 0f, 68.3f),    // 10 NE corner entry
            new(50.4f, 0f, 87.4f),    // 11 NE corner, heading west
            new(20.2f, 0f, 95.2f),    // 12 north street
            new(-6.7f, 0f, 89.6f),    // 13 north street dip
            new(-34.7f, 0f, 95.2f),   // 14 north street
            new(-60.5f, 0f, 82.9f),   // 15 NW corner
            new(-71.7f, 0f, 53.8f),   // 16 west return heading south
            new(-62.7f, 0f, 26.9f),   // 17 west dog-leg in
            new(-71.7f, 0f, 0f),      // 18 west dog-leg out
            new(-62.7f, 0f, -26.9f),  // 19 west dog-leg in
            new(-68.3f, 0f, -50.4f),  // 20 west return exit
            new(-67.2f, 0f, -65.0f)   // 21 SW tight corner approach
        };

        public static int WaypointCount => ControlPointData.Length * SamplesPerControlPoint;

        public static DowntownStageDefinition Definition => new(
            id: StageId,
            arabicName: ArabicName,
            englishName: EnglishName,
            difficulty: Difficulty,
            rivalCount: RivalCount,
            waypointCount: WaypointCount,
            checkpointGateCount: CheckpointGateIndices().Length,
            roadWidthMeters: RoadWidth,
            routeLengthMeters: RouteLengthMeters());

        /// <summary>Authored control points (a copy; mutating it is harmless).</summary>
        public static Vector3[] ControlPoints() => (Vector3[])ControlPointData.Clone();

        /// <summary>
        /// Closed Catmull-Rom sampling of the control loop, 3 samples per
        /// control point = 66 ordered route points (~576 m), comparable to
        /// the existing Cairo/Nile circuits so checkpoint/AI/traffic
        /// cadences stay in family.
        /// </summary>
        public static Vector3[] SampleRoute()
        {
            var count = ControlPointData.Length;
            var route = new Vector3[count * SamplesPerControlPoint];
            for (var i = 0; i < count; i++)
            {
                var p0 = ControlPointData[(i - 1 + count) % count];
                var p1 = ControlPointData[i];
                var p2 = ControlPointData[(i + 1) % count];
                var p3 = ControlPointData[(i + 2) % count];
                for (var k = 0; k < SamplesPerControlPoint; k++)
                    route[i * SamplesPerControlPoint + k] =
                        CatmullRom(p0, p1, p2, p3, k / (float)SamplesPerControlPoint);
            }
            return route;
        }

        /// <summary>
        /// Route polyline in world XZ for the stage-select card minimap
        /// (StageBuilderResolver normalizes it). Vector2(x, z) pairs.
        /// </summary>
        public static Vector2[] PreviewRoutePoints()
        {
            var route = SampleRoute();
            var points = new Vector2[route.Length];
            for (var i = 0; i < route.Length; i++)
                points[i] = new Vector2(route[i].x, route[i].z);
            return points;
        }

        public static float RouteLengthMeters()
        {
            var route = SampleRoute();
            var length = 0f;
            for (var i = 0; i < route.Length; i++)
                length += Vector3.Distance(route[i], route[(i + 1) % route.Length]);
            return length;
        }

        /// <summary>
        /// Waypoint indices carrying a visual checkpoint gate, in race
        /// order. Index 0 is the start/finish gantry. The ordered race
        /// checkpoints themselves remain RaceDirector's per-waypoint
        /// triggers.
        /// </summary>
        public static int[] CheckpointGateIndices()
        {
            var gates = new List<int>();
            for (var i = 0; i < WaypointCount; i += CheckpointGateEvery)
                gates.Add(i);
            return gates.ToArray();
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return 0.5f * (2f * p1
                           + (-p0 + p2) * t
                           + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                           + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // ------------------------------------------------------------------
        // Build
        // ------------------------------------------------------------------

        public static TrackRuntime Build(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));

            var track = new TrackRuntime();
            track.OwnsGuardrailColliders = true; // Q1 exact-face rail built here
            var root = new GameObject("DOWNTOWN // وسط البلد").transform;
            root.SetParent(parent, false);

            var route = SampleRoute();
            var frames = RouteFrames(route);
            var palette = new Palette();
            var batch = new MeshBatch();
            // Advanced graphics: repeated props (lamp lanterns, windows,
            // palm trunks...) register as GPU instances on Mid+ tiers;
            // on Low / without instancing support the collector stays
            // inactive and the merged batch below is the fallback.
            var props = new InstancedPropCollector(StageId);
            batch.EnableInstancing(props,
                new[] { palette.LampGlow, palette.WindowWarm, palette.WindowDim, palette.WindowCyan, palette.WindowDark, palette.ShopGlow, palette.ChevronBar, palette.KerbRed, palette.TramSleeper, palette.NeonSigns[0], palette.NeonSigns[1], palette.NeonSigns[2], palette.NeonSigns[3], palette.NeonSigns[4] },
                new[] { palette.PalmTrunk, palette.PalmTrunkDark, palette.LampIron },
                new[] { palette.LampIron });

            BuildGroundAndPlaza(batch, palette, route);
            BuildRoadAndTram(batch, palette, route, frames);
            BuildGuardrail(batch, palette, root, route);
            BuildFacades(batch, palette, route, frames);
            BuildCafesAndStreetFurniture(batch, palette, root, route, frames);
            BuildParkedCars(batch, palette, root, route, frames);
            BuildLampsAndCatenary(batch, palette, route, frames);
            BuildSkylineBackdrop(batch, palette, route);
            BuildGatesAndGantry(batch, palette, root, route, frames);
            batch.Flush(root, "Downtown Merged");
            props.Flush();

            BuildWaypointsAndCollision(root, track, route, frames);
            BuildPracticalLights(root, route, frames);

            root.gameObject.AddComponent<DowntownNightAtmosphere>();
            DowntownNightAtmosphere.Apply();

            Debug.Log(
                $"AFAREET_STAGE_DOWNTOWN_ACTIVE id={StageId} difficulty={Difficulty} " +
                $"waypoints={route.Length} routeMeters={RouteLengthMeters():0} " +
                $"gates={CheckpointGateIndices().Length} practicals={PracticalLightCount} verified=false");
            return track;
        }

        private readonly struct Frame
        {
            public Frame(Vector3 tangent, Vector3 right)
            {
                Tangent = tangent;
                Right = right;
            }

            public Vector3 Tangent { get; }
            public Vector3 Right { get; }
        }

        private static Frame[] RouteFrames(Vector3[] route)
        {
            var frames = new Frame[route.Length];
            for (var i = 0; i < route.Length; i++)
            {
                var prev = route[(i - 1 + route.Length) % route.Length];
                var next = route[(i + 1) % route.Length];
                var tangent = next - prev;
                tangent.y = 0f;
                tangent.Normalize();
                var right = Vector3.Cross(Vector3.up, tangent).normalized;
                frames[i] = new Frame(tangent, right);
            }
            return frames;
        }

        /// <summary>Deterministic 0..1 hash so the stage is identical every build.</summary>
        private static float Hash(int seed)
        {
            unchecked
            {
                var x = (uint)(seed * 2654435761u + 1013904223u);
                x ^= x >> 13;
                x *= 1274126177u;
                x ^= x >> 16;
                return (x & 0xFFFFFF) / 16777215f;
            }
        }

        private static float MinRouteDistance(Vector3 point, Vector3[] route)
        {
            var best = float.MaxValue;
            for (var i = 0; i < route.Length; i++)
            {
                var d = Vector3.Distance(point, route[i]);
                if (d < best) best = d;
            }
            return best;
        }

        private static Vector3 At(Vector3 point, Vector3 right, float lateral, float y)
        {
            var v = point + right * lateral;
            v.y = y;
            return v;
        }

        /// <summary>
        /// XZ distance from a point to the centreline polyline (segments,
        /// not just sample points). Near tight corners a prop offset from
        /// its own sample can still intrude on the adjacent segment, so
        /// every ground-prop placement is checked with this, not with its
        /// nominal lateral alone.
        /// </summary>
        private static float RouteClearance(Vector3 point, Vector3[] route)
        {
            var best = float.MaxValue;
            for (var i = 0; i < route.Length; i++)
            {
                var a = route[i];
                var b = route[(i + 1) % route.Length];
                var abx = b.x - a.x;
                var abz = b.z - a.z;
                var lengthSq = abx * abx + abz * abz;
                var t = lengthSq > 0f
                    ? Mathf.Clamp01(((point.x - a.x) * abx + (point.z - a.z) * abz) / lengthSq)
                    : 0f;
                var dx = point.x - (a.x + abx * t);
                var dz = point.z - (a.z + abz * t);
                var d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>Round prop of the given radius fully behind the guardrail back.</summary>
        private static bool ClearOfCorridor(Vector3 point, Vector3[] route, float extent) =>
            RouteClearance(point, route) > GuardrailOuterOffsetMeters + extent;

        /// <summary>
        /// Rectangular footprint (half extents in the prop's local X/Z)
        /// fully behind the guardrail back. Samples a 5x5 grid so a long
        /// prop beside a bend is checked along its whole length, not
        /// only at its corners.
        /// </summary>
        private static bool FootprintClear(
            Vector3 centre, Quaternion rotation, float halfX, float halfZ, Vector3[] route)
        {
            for (var ix = -2; ix <= 2; ix++)
            {
                for (var iz = -2; iz <= 2; iz++)
                {
                    var sample = centre + rotation * new Vector3(
                        halfX * ix * 0.5f, 0f, halfZ * iz * 0.5f);
                    if (RouteClearance(sample, route) <= GuardrailOuterOffsetMeters)
                        return false;
                }
            }
            return true;
        }

        /// <summary>Exact-extent box collider for a solid prop behind the rail.</summary>
        private static void AddPropCollider(
            Transform root, string name, Vector3 centre, Vector3 size, Quaternion rotation)
        {
            var host = new GameObject(name);
            host.transform.SetParent(root, false);
            host.transform.SetPositionAndRotation(centre, rotation);
            host.AddComponent<BoxCollider>().size = size;
        }

        // ------------------------------------------------------------------
        // Ground, central plaza, fountain
        // ------------------------------------------------------------------

        private static void BuildGroundAndPlaza(MeshBatch batch, Palette p, Vector3[] route)
        {
            // City ground slab under everything; facades sit on it.
            batch.AddQuad(p.CityGround,
                new Vector3(-230f, 0f, -230f), new Vector3(230f, 0f, -230f),
                new Vector3(230f, 0f, 230f), new Vector3(-230f, 0f, 230f), flip: true);
            // Paved infield blocks (slightly raised, warmer than asphalt)
            // so the inside of the loop reads as city blocks, not void.
            batch.AddQuad(p.BlockPaving,
                new Vector3(-52f, 0.08f, -58f), new Vector3(54f, 0.08f, -58f),
                new Vector3(54f, 0.08f, 74f), new Vector3(-52f, 0.08f, 74f), flip: true);

            // Central plaza: circular paving, fountain basin with emissive
            // water, central jet column, ring of benches and planter palms.
            // Plaza centre is >45 m from every route point.
            var plaza = new Vector3(2f, 0f, 8f);
            batch.AddDisc(p.PlazaStone, plaza + Vector3.up * 0.14f, 17f, Vector3.up, 36);
            batch.AddDisc(p.PlazaInlay, plaza + Vector3.up * 0.17f, 12.5f, Vector3.up, 36);
            batch.AddCylinder(p.PlazaStone, plaza + Vector3.up * 0.14f,
                plaza + Vector3.up * 0.95f, 6.4f, 28);
            batch.AddDisc(p.FountainWater, plaza + Vector3.up * 0.88f, 5.9f, Vector3.up, 28);
            batch.AddCylinder(p.PlazaStone, plaza + Vector3.up * 0.8f,
                plaza + Vector3.up * 3.4f, 0.55f, 10);
            batch.AddCylinder(p.PlazaStone, plaza + Vector3.up * 2.5f,
                plaza + Vector3.up * 2.85f, 2.1f, 18);
            batch.AddDisc(p.FountainWater, plaza + Vector3.up * 2.82f, 1.95f, Vector3.up, 18);
            batch.AddCone(p.FountainWater, plaza + Vector3.up * 3.4f, 0.7f, 1.6f, 10);
            // Falling-water sheets: translucent-look emissive cones.
            batch.AddCone(p.FountainSheet, plaza + Vector3.up * 0.95f, 5.6f, 1.7f, 24);
            for (var i = 0; i < 8; i++)
            {
                var angle = i / 8f * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var benchPos = plaza + dir * 10.5f + Vector3.up * 0.55f;
                var rot = Quaternion.LookRotation(-dir);
                batch.AddBox(p.BenchMetal, benchPos, new Vector3(2.6f, 0.16f, 0.65f), rot);
                batch.AddBox(p.BenchMetal, benchPos + dir * 0.34f + Vector3.up * 0.42f,
                    new Vector3(2.6f, 0.55f, 0.12f), rot);
                batch.AddBox(p.LampIron, benchPos - Vector3.up * 0.28f,
                    new Vector3(2.3f, 0.42f, 0.5f), rot);
                Palm(batch, p, plaza + dir * 15.2f + Vector3.up * 0.14f, 4100 + i * 13, 1.05f);
                Lamp(batch, p, plaza + dir * 13.4f + Vector3.up * 0.14f, dir, 1f);
            }
            // Original obelisk-like plaza monument north of the fountain.
            var monument = plaza + new Vector3(0f, 0f, 26f);
            if (MinRouteDistance(monument, route) > 24f)
            {
                batch.AddBox(p.PlazaStone, monument + Vector3.up * 1.1f,
                    new Vector3(4.6f, 2.2f, 4.6f), Quaternion.identity);
                batch.AddBox(p.MonumentStone, monument + Vector3.up * 8.2f,
                    new Vector3(1.7f, 12f, 1.7f), Quaternion.identity);
                batch.AddCone(p.GateGold, monument + Vector3.up * 14.2f, 1.35f, 2.2f, 4);
                for (var s = 0; s < 4; s++)
                {
                    var a = s * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    batch.AddBox(p.LampGlow, monument + d * 2.6f + Vector3.up * 2.5f,
                        new Vector3(0.4f, 0.55f, 0.4f), Quaternion.identity);
                }
            }
        }

        // ------------------------------------------------------------------
        // Road ribbon, tram rails, markings, kerbs
        // ------------------------------------------------------------------

        private static void BuildRoadAndTram(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            var half = RoadWidth * 0.5f;
            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                var a = route[i];
                var b = route[j];
                var ra = frames[i].Right;
                var rb = frames[j].Right;

                // Asphalt ribbon between shared offset edges: no gaps or
                // overlaps on corners, unlike per-segment rectangles.
                batch.AddQuad(p.Asphalt,
                    At(a, ra, -half, RoadSurfaceY), At(a, ra, half, RoadSurfaceY),
                    At(b, rb, half, RoadSurfaceY), At(b, rb, -half, RoadSurfaceY), flip: true);
                // Gutter channels + solid edge lines.
                Strip(batch, p.Gutter, a, ra, b, rb, half - 0.55f, half, RoadSurfaceY + 0.012f);
                Strip(batch, p.Gutter, a, ra, b, rb, -half, -half + 0.55f, RoadSurfaceY + 0.012f);
                Strip(batch, p.EdgeLine, a, ra, b, rb, half - 0.85f, half - 0.62f, RoadSurfaceY + 0.02f);
                Strip(batch, p.EdgeLine, a, ra, b, rb, -half + 0.62f, -half + 0.85f, RoadSurfaceY + 0.02f);
                // Q1 shoulder: 2.5 m flush rumble strip each side between
                // the drivable edge (7 m) and the guardrail face (9.5 m).
                // Paint/flush geometry only — no collider, no penalty; the
                // road collision slab supports it (see
                // BuildWaypointsAndCollision). Red/white rumble band at
                // the drivable edge, neon strip at the rail face so the
                // corridor reads at speed.
                var face = GuardrailFaceOffsetMeters;
                Strip(batch, p.Gutter, a, ra, b, rb, half, face, RoadSurfaceY + 0.006f);
                Strip(batch, p.Gutter, a, ra, b, rb, -face, -half, RoadSurfaceY + 0.006f);
                var rumble = i % 2 == 0 ? p.KerbRed : p.EdgeLine;
                Strip(batch, rumble, a, ra, b, rb, half + 0.05f, half + 0.55f, RoadSurfaceY + 0.012f);
                Strip(batch, rumble, a, ra, b, rb, -half - 0.55f, -half - 0.05f, RoadSurfaceY + 0.012f);
                Strip(batch, p.GateTeal, a, ra, b, rb, face - 0.38f, face - 0.16f, RoadSurfaceY + 0.012f);
                Strip(batch, p.GateTeal, a, ra, b, rb, -face + 0.16f, -face + 0.38f, RoadSurfaceY + 0.012f);
                // Sidewalks live behind the guardrail back (9.8 m): cafes,
                // parked cars and street furniture stand on these.
                var outer = GuardrailOuterOffsetMeters;
                Strip(batch, p.Sidewalk, a, ra, b, rb, outer, outer + 4.0f, SidewalkY);
                Strip(batch, p.Sidewalk, a, ra, b, rb, -outer - 4.0f, -outer, SidewalkY);
                // Decorative paving band down each sidewalk.
                Strip(batch, p.SidewalkInlay, a, ra, b, rb, outer + 2.8f, outer + 3.3f, SidewalkY + 0.015f);
                Strip(batch, p.SidewalkInlay, a, ra, b, rb, -outer - 3.3f, -outer - 2.8f, SidewalkY + 0.015f);
                // Kerb faces at the guardrail back, behind the rail.
                batch.AddQuad(p.Curb,
                    At(a, ra, outer, RoadSurfaceY), At(a, ra, outer, SidewalkY),
                    At(b, rb, outer, SidewalkY), At(b, rb, outer, RoadSurfaceY));
                batch.AddQuad(p.Curb,
                    At(a, ra, -outer, SidewalkY), At(a, ra, -outer, RoadSurfaceY),
                    At(b, rb, -outer, RoadSurfaceY), At(b, rb, -outer, SidewalkY));

                // Embedded tram track in the left lane: twin polished
                // steel rails on dark sleeper bed, running the whole loop
                // (the avenue's tram line continues around the circuit).
                Strip(batch, p.TramBed, a, ra, b, rb, -4.55f, -2.05f, RoadSurfaceY + 0.014f);
                Strip(batch, p.TramRail, a, ra, b, rb, -4.22f, -4.02f, RoadSurfaceY + 0.045f);
                Strip(batch, p.TramRail, a, ra, b, rb, -2.58f, -2.38f, RoadSurfaceY + 0.045f);
                var mid = (a + b) * 0.5f;
                var midRight = (ra + rb).normalized;
                var sleeper = mid + midRight * -3.3f;
                sleeper.y = RoadSurfaceY + 0.028f;
                batch.AddBox(p.TramSleeper, sleeper, new Vector3(2.3f, 0.035f, 0.42f),
                    Quaternion.LookRotation(frames[i].Tangent));

                // Dashed centre + right lane lines (left lane is tram bed).
                Dash(batch, p.CentreLine, a, ra, b, rb, 0f, 0.20f);
                Dash(batch, p.LaneLine, a, ra, b, rb, 3.5f, 0.15f);

                // Red/white apex kerbing on the inside of tight corners,
                // flush paint across the rumble band (no raised kerb in
                // the shoulder): turn direction from the signed cross
                // product.
                var prev = route[(i - 1 + route.Length) % route.Length];
                var turn = Vector3.Cross(a - prev, b - a).y;
                var turnAngle = Vector3.Angle(a - prev, b - a);
                if (turnAngle > 13f)
                {
                    var inside = turn > 0f ? -1f : 1f;
                    var kerbMat = i % 2 == 0 ? p.KerbRed : p.EdgeLine;
                    Strip(batch, kerbMat, a, ra, b, rb,
                        inside * (half - 0.05f), inside * (half + 0.55f), RoadSurfaceY + 0.018f);
                }

                // Drain grates alternating sides.
                if (i % 4 == 0)
                {
                    var side = i % 8 == 0 ? 1f : -1f;
                    var centre = mid + midRight * side * (half - 0.28f);
                    centre.y = RoadSurfaceY + 0.03f;
                    batch.AddBox(p.DrainDark, centre, new Vector3(0.5f, 0.03f, 0.9f),
                        Quaternion.LookRotation(frames[i].Tangent));
                }
            }

            // Zebra crossings at the four city corners + tram stop.
            Crosswalk(batch, p, route, frames, 14);
            Crosswalk(batch, p, route, frames, 32);
            Crosswalk(batch, p, route, frames, 44);
            Crosswalk(batch, p, route, frames, 62);
        }

        private static void Strip(
            MeshBatch batch, Material mat,
            Vector3 a, Vector3 ra, Vector3 b, Vector3 rb,
            float from, float to, float y)
        {
            batch.AddQuad(mat,
                At(a, ra, from, y), At(a, ra, to, y),
                At(b, rb, to, y), At(b, rb, from, y), flip: true);
        }

        private static void Dash(
            MeshBatch batch, Material mat,
            Vector3 a, Vector3 ra, Vector3 b, Vector3 rb,
            float lateral, float width)
        {
            var start = Vector3.Lerp(a, b, 0.22f);
            var end = Vector3.Lerp(a, b, 0.78f);
            var rStart = Vector3.Lerp(ra, rb, 0.22f).normalized;
            var rEnd = Vector3.Lerp(ra, rb, 0.78f).normalized;
            var y = RoadSurfaceY + 0.025f;
            batch.AddQuad(mat,
                At(start, rStart, lateral - width, y), At(start, rStart, lateral + width, y),
                At(end, rEnd, lateral + width, y), At(end, rEnd, lateral - width, y), flip: true);
        }

        private static void Crosswalk(MeshBatch batch, Palette p, Vector3[] route, Frame[] frames, int index)
        {
            var point = route[index % route.Length];
            var right = frames[index % route.Length].Right;
            var tangent = frames[index % route.Length].Tangent;
            for (var s = -3; s <= 3; s++)
            {
                var centre = point + right * (s * 1.8f);
                centre.y = RoadSurfaceY + 0.055f;
                batch.AddBox(p.EdgeLine, centre, new Vector3(0.9f, 0.03f, 3.2f),
                    Quaternion.LookRotation(tangent));
            }
        }

        // ------------------------------------------------------------------
        // Continuous guardrail: dark metal panel on a concrete plinth,
        // neon strip flush with the inner face, exact-face collider.
        //
        // Geometry: each route segment gets one rail box whose inner
        // face lies on the segment's offset line at |lateral| 9.5 m.
        // Box ends sit on the miter intersections of neighbouring offset
        // lines, so the face is exactly 9.5 m from the centreline
        // polyline everywhere (a plain frame-offset chord dips to
        // ~8.7 m inside the tight SW corner). Where an inside-corner
        // segment's offset face would trim to nothing (segment 62,
        // left side), that segment is dropped and its neighbours are
        // extended to their mutual miter, keeping the rail continuous
        // with no gap and no intrusion: 131 boxes total.
        // ------------------------------------------------------------------

        /// <summary>Guardrail collider count both sides (131 on this route).</summary>
        public static int GuardrailColliderCount()
        {
            var route = SampleRoute();
            return KeptRailSegments(1f, route).Count +
                   KeptRailSegments(-1f, route).Count;
        }

        private static Vector3 SegmentDirection(Vector3[] route, int i)
        {
            var d = route[(i + 1) % route.Length] - route[i];
            d.y = 0f;
            return d.normalized;
        }

        private static Vector3 SegmentRight(Vector3[] route, int i) =>
            Vector3.Cross(Vector3.up, SegmentDirection(route, i)).normalized;

        /// <summary>Intersection of the guardrail face lines of two segments.</summary>
        private static Vector3 FaceIntersection(
            Vector3[] route, int segA, int segB, float side)
        {
            var dirA = SegmentDirection(route, segA);
            var dirB = SegmentDirection(route, segB);
            var pointA = route[segA] + SegmentRight(route, segA) * (side * GuardrailFaceOffsetMeters);
            var pointB = route[segB] + SegmentRight(route, segB) * (side * GuardrailFaceOffsetMeters);
            var det = dirA.x * -dirB.z - dirA.z * -dirB.x;
            if (Mathf.Abs(det) < 1e-6f)
            {
                pointA.y = RoadSurfaceY;
                return pointA;
            }
            var rhs = pointB - pointA;
            var t = (rhs.x * -dirB.z - rhs.z * -dirB.x) / det;
            var hit = pointA + dirA * t;
            hit.y = RoadSurfaceY;
            return hit;
        }

        /// <summary>
        /// Segments whose miter-trimmed face has positive length on this
        /// side. A non-positive length means the offset lines cross
        /// inside the segment (inside of a corner tighter than the
        /// offset); the neighbours' mutual miter bounds the corridor
        /// there instead.
        /// </summary>
        private static List<int> KeptRailSegments(float side, Vector3[] route)
        {
            var kept = new List<int>();
            for (var i = 0; i < route.Length; i++)
            {
                var prev = (i - 1 + route.Length) % route.Length;
                var next = (i + 1) % route.Length;
                var a = FaceIntersection(route, prev, i, side);
                var b = FaceIntersection(route, i, next, side);
                var length = Vector3.Dot(b - a, SegmentDirection(route, i));
                if (length > 0.4f) kept.Add(i);
            }
            return kept;
        }

        private static void BuildGuardrail(
            MeshBatch batch, Palette p, Transform root, Vector3[] route)
        {
            foreach (var side in new[] { 1f, -1f })
            {
                var kept = KeptRailSegments(side, route);
                for (var k = 0; k < kept.Count; k++)
                {
                    var i = kept[k];
                    var prev = kept[(k - 1 + kept.Count) % kept.Count];
                    var next = kept[(k + 1) % kept.Count];
                    var a = FaceIntersection(route, prev, i, side);
                    var b = FaceIntersection(route, i, next, side);
                    var dir = SegmentDirection(route, i);
                    var right = SegmentRight(route, i);
                    var length = Vector3.Distance(a, b);
                    var rotation = Quaternion.LookRotation(dir);
                    // Box centre: face midpoint pushed out by half the
                    // panel thickness, so the visible inner face and the
                    // collider inner face are the same plane at 9.5 m.
                    var centre = (a + b) * 0.5f +
                                 right * (side * GuardrailThicknessMeters * 0.5f);
                    centre.y = RoadSurfaceY + GuardrailHeightMeters * 0.5f;

                    // Concrete plinth (0..0.28 m), dark metal panel
                    // (0.28..0.90 m), top rail (0.90..1.02 m), all the
                    // same thickness; neon strip flush with the face.
                    batch.AddBox(p.GuardrailConcrete,
                        centre + Vector3.down * (GuardrailHeightMeters * 0.5f - 0.14f),
                        new Vector3(GuardrailThicknessMeters, 0.28f, length), rotation);
                    batch.AddBox(p.GuardrailMetal,
                        centre + Vector3.up * 0.08f,
                        new Vector3(GuardrailThicknessMeters, 0.62f, length), rotation);
                    batch.AddBox(p.GuardrailMetal,
                        centre + Vector3.up * (GuardrailHeightMeters * 0.5f - 0.06f),
                        new Vector3(GuardrailThicknessMeters, 0.12f, length), rotation);
                    batch.AddBox(p.GateTeal,
                        centre - right * (side * (GuardrailThicknessMeters * 0.5f - 0.02f))
                               + Vector3.up * 0.21f,
                        new Vector3(0.04f, 0.12f, length), rotation);

                    AddPropCollider(root, "Downtown Guardrail Collision", centre,
                        new Vector3(GuardrailThicknessMeters,
                            GuardrailHeightMeters, length), rotation);
                }
            }
        }

        // ------------------------------------------------------------------
        // Dense facades: lit windows, balconies, shutters, shopfronts, signs
        // ------------------------------------------------------------------

        private static void BuildFacades(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            // A building every 3rd sample on BOTH sides: continuous street
            // walls are what make downtown feel downtown. Clearance check
            // keeps corners/dog-legs from swallowing the opposite street.
            for (var i = 0; i < route.Length; i += 3)
            {
                foreach (var side in new[] { 1f, -1f })
                {
                    var seed = 6000 + i * 37 + (side > 0f ? 11 : 23);
                    if (Hash(seed) < 0.07f) continue; // rare side-street gap
                    // Pushed 1 m out from the pre-Q1 street wall so the
                    // facade front (and its awning/balcony overhangs)
                    // stays behind the guardrail and the sidewalk props.
                    var offset = 18.5f + Hash(seed + 1) * 3.5f;
                    var centre = At(route[i], frames[i].Right, side * offset, 0f);
                    if (MinRouteDistance(centre, route) < 15.5f) continue;
                    Building(batch, p, centre, frames[i].Right * side, seed, i, route);
                }
            }
            // Second row behind the street wall, taller, sparser: depth
            // over the rooftops so gaps never show empty sky at street level.
            for (var i = 1; i < route.Length; i += 4)
            {
                foreach (var side in new[] { 1f, -1f })
                {
                    var seed = 9100 + i * 41 + (side > 0f ? 5 : 17);
                    var offset = 34f + Hash(seed + 1) * 10f;
                    var centre = At(route[i], frames[i].Right, side * offset, 0f);
                    if (MinRouteDistance(centre, route) < 26f) continue;
                    Building(batch, p, centre, frames[i].Right * side, seed, i, route);
                }
            }
        }

        private static void Building(
            MeshBatch batch, Palette p, Vector3 centre, Vector3 outward, int seed,
            int routeIndex, Vector3[] route)
        {
            var width = 11f + Hash(seed + 2) * 6f;
            var depth = 10f + Hash(seed + 3) * 4f;
            var height = 15f + Hash(seed + 4) * 20f;
            var facing = -outward; // facade looks back at the road
            var rotation = Quaternion.LookRotation(facing);
            var facade = p.Facades[Mathf.FloorToInt(Hash(seed + 5) * p.Facades.Length) % p.Facades.Length];
            var front = depth * 0.5f;

            // Q1: the whole front face (centre + both corners) must stay
            // behind the guardrail back, including against the adjacent
            // street segment at corners/dog-legs. Ground-floor
            // protrusions reach at most ~0.05 m proud of the front face;
            // awnings/balconies/blade signs are overhead (>= 3.1 m).
            var frontCentre = centre - outward * front;
            var widthAxis = Vector3.Cross(Vector3.up, facing).normalized;
            foreach (var along in new[] { -0.5f, 0f, 0.5f })
            {
                if (RouteClearance(frontCentre + widthAxis * (width * along), route)
                    <= GuardrailOuterOffsetMeters + 0.05f)
                    return;
            }

            batch.AddBox(facade, centre + Vector3.up * (height * 0.5f),
                new Vector3(width, height, depth), rotation);
            // Stone base band, floor string-courses, cornice + parapet.
            batch.AddBox(p.RoofTrim, centre + rotation * new Vector3(0f, 0.7f, front + 0.08f),
                new Vector3(width + 0.2f, 1.4f, 0.24f), rotation);
            for (var floor = 1; floor * 3.2f < height - 1f; floor++)
                batch.AddBox(p.RoofTrim,
                    centre + rotation * new Vector3(0f, floor * 3.2f + 0.35f, front + 0.06f),
                    new Vector3(width + 0.16f, 0.22f, 0.2f), rotation);
            batch.AddBox(p.RoofTrim, centre + Vector3.up * (height + 0.25f),
                new Vector3(width + 0.6f, 0.5f, depth + 0.6f), rotation);
            batch.AddBox(facade, centre + Vector3.up * (height + 0.85f),
                new Vector3(width - 0.4f, 0.75f, depth - 0.4f), rotation);
            // Roof clutter: water tank, AC boxes, satellite dishes.
            var tankLocal = new Vector3((Hash(seed + 6) - 0.5f) * width * 0.5f, 0f,
                (Hash(seed + 7) - 0.5f) * depth * 0.5f);
            var tankPos = centre + rotation * tankLocal + Vector3.up * height;
            batch.AddCylinder(p.RoofTank, tankPos + Vector3.up * 0.5f,
                tankPos + Vector3.up * 2.3f, 1.0f, 9);
            batch.AddCone(p.RoofTank, tankPos + Vector3.up * 2.3f, 1.1f, 0.75f, 9);
            for (var a = 0; a < 4; a++)
            {
                var local = new Vector3((Hash(seed + 8 + a) - 0.5f) * width * 0.72f, 0f,
                    (Hash(seed + 12 + a) - 0.5f) * depth * 0.72f);
                batch.AddBox(p.RoofTrim,
                    centre + rotation * local + Vector3.up * (height + 0.6f),
                    new Vector3(1.15f, 0.85f, 0.85f), rotation);
            }
            var dishLocal = new Vector3((Hash(seed + 16) - 0.5f) * width * 0.6f, 0f, front - 1.2f);
            var dishPos = centre + rotation * dishLocal + Vector3.up * (height + 1.15f);
            batch.AddDisc(p.RoofTrim, dishPos, 0.85f,
                rotation * new Vector3(0f, 0.65f, 1f), 12);
            batch.AddCylinder(p.LampIron, dishPos - Vector3.up * 0.9f, dishPos, 0.06f, 6);

            // Balconies with iron railings on most facades.
            var hasBalconies = Hash(seed + 17) > 0.3f;
            if (hasBalconies)
            {
                for (var floor = 1; floor * 3.2f < height - 1.6f; floor++)
                {
                    var y = floor * 3.2f + 0.55f;
                    batch.AddBox(p.RoofTrim,
                        centre + rotation * new Vector3(0f, y, front + 0.62f),
                        new Vector3(width * 0.78f, 0.18f, 1.25f), rotation);
                    batch.AddBox(p.RailingIron,
                        centre + rotation * new Vector3(0f, y + 0.55f, front + 1.22f),
                        new Vector3(width * 0.78f, 0.85f, 0.07f), rotation);
                    batch.AddBox(p.RailingIron,
                        centre + rotation * new Vector3(0f, y + 1.0f, front + 1.22f),
                        new Vector3(width * 0.78f, 0.09f, 0.12f), rotation);
                }
            }

            // Lit windows with shutters; some dark, most warm, a few cyan
            // (offices/TVs). Window boxes sit proud of the facade.
            var cols = Mathf.Max(3, Mathf.FloorToInt(width / 2.4f));
            var rows = Mathf.Max(3, Mathf.FloorToInt((height - 3.6f) / 3.2f));
            for (var row = 0; row < rows; row++)
            {
                for (var col = 0; col < cols; col++)
                {
                    var wseed = seed * 131 + row * 19 + col * 7;
                    var lit = Hash(wseed);
                    var local = new Vector3(
                        (col - (cols - 1) * 0.5f) * 2.4f,
                        4.1f + row * 3.2f,
                        front + 0.07f);
                    var mat = lit < 0.30f ? p.WindowDark
                        : lit > 0.93f ? p.WindowCyan
                        : lit > 0.70f ? p.WindowWarm : p.WindowDim;
                    batch.AddBox(mat, centre + rotation * local,
                        new Vector3(1.1f, 1.6f, 0.12f), rotation);
                    // Shutters flanking a share of the windows.
                    if (Hash(wseed + 3) > 0.55f)
                    {
                        foreach (var s in new[] { -1f, 1f })
                            batch.AddBox(p.Shutter,
                                centre + rotation * (local + new Vector3(s * 0.82f, 0f, 0.02f)),
                                new Vector3(0.48f, 1.6f, 0.07f), rotation);
                    }
                    // Wall AC unit under some windows.
                    if (Hash(wseed + 5) > 0.72f)
                        batch.AddBox(p.RoofTrim,
                            centre + rotation * (local + new Vector3(0.35f, -1.15f, 0.28f)),
                            new Vector3(0.85f, 0.6f, 0.5f), rotation);
                }
            }

            // Ground floor: shopfront glow, striped awning, neon signage
            // board + perpendicular blade sign with calligraphy strokes.
            if (Hash(seed + 18) > 0.22f)
            {
                var shopIndex = (routeIndex + seed) % ShopNames.Length;
                var neon = p.NeonSigns[shopIndex % p.NeonSigns.Length];
                batch.AddBox(p.ShopGlow,
                    centre + rotation * new Vector3(0f, 1.7f, front + 0.12f),
                    new Vector3(width * 0.8f, 2.9f, 0.18f), rotation);
                // Mullions dividing the shopfront glass.
                for (var m = -2; m <= 2; m++)
                    batch.AddBox(p.LampIron,
                        centre + rotation * new Vector3(m * width * 0.16f, 1.7f, front + 0.24f),
                        new Vector3(0.12f, 2.9f, 0.08f), rotation);
                // Awning, alternating colours, tilted over the sidewalk.
                var awning = (seed / 7) % 2 == 0 ? p.AwningRed : p.AwningTeal;
                batch.AddBox(awning,
                    centre + rotation * new Vector3(0f, 3.45f, front + 1.05f),
                    new Vector3(width * 0.86f, 0.12f, 2.2f),
                    rotation * Quaternion.Euler(-17f, 0f, 0f));
                for (var stripe = -3; stripe <= 3; stripe += 2)
                    batch.AddBox(p.AwningStripe,
                        centre + rotation * new Vector3(stripe * width * 0.11f, 3.52f, front + 1.05f),
                        new Vector3(width * 0.09f, 0.13f, 2.2f),
                        rotation * Quaternion.Euler(-17f, 0f, 0f));
                // Sign board above the awning with neon stroke glyphs.
                batch.AddBox(p.SignBoard,
                    centre + rotation * new Vector3(0f, 4.45f, front + 0.3f),
                    new Vector3(width * 0.82f, 1.05f, 0.22f), rotation);
                SignStrokes(batch, neon, centre, rotation,
                    new Vector3(0f, 4.45f, front + 0.46f), width * 0.72f, seed + 31);
                // Blade sign sticking out over the sidewalk, both faces.
                var bladeX = (Hash(seed + 19) - 0.5f) * width * 0.6f;
                batch.AddBox(p.SignBoard,
                    centre + rotation * new Vector3(bladeX, 5.6f, front + 1.15f),
                    new Vector3(0.18f, 2.6f, 1.5f), rotation);
                batch.AddBox(neon,
                    centre + rotation * new Vector3(bladeX, 5.6f, front + 1.15f),
                    new Vector3(0.24f, 2.3f, 1.2f), rotation);
                batch.AddBeam(p.LampIron,
                    centre + rotation * new Vector3(bladeX, 7.05f, front),
                    centre + rotation * new Vector3(bladeX, 7.05f, front + 1.7f), 0.07f);
            }
            else
            {
                // Residential entrance: arched-look door, lanterns, steps.
                batch.AddBox(p.DoorWood,
                    centre + rotation * new Vector3(0f, 1.65f, front + 0.12f),
                    new Vector3(1.9f, 3.3f, 0.2f), rotation);
                batch.AddCone(p.RoofTrim,
                    centre + rotation * new Vector3(0f, 3.35f, front + 0.3f), 1.35f, 0.7f, 4);
                foreach (var s in new[] { -1f, 1f })
                    batch.AddBox(p.LampGlow,
                        centre + rotation * new Vector3(s * 1.5f, 2.7f, front + 0.4f),
                        new Vector3(0.3f, 0.44f, 0.3f), rotation);
            }
        }

        /// <summary>
        /// Original neon calligraphy-stroke glyphs on a sign board: a
        /// deterministic row of connected strokes, dots and ascenders that
        /// reads as Arabic neon script at driving speed without copying
        /// any real sign. The invented name itself is in ShopNames.
        /// </summary>
        private static void SignStrokes(
            MeshBatch batch, Material neon, Vector3 centre, Quaternion rotation,
            Vector3 boardLocal, float boardWidth, int seed)
        {
            var glyphs = 7;
            var step = boardWidth / glyphs;
            for (var g = 0; g < glyphs; g++)
            {
                var x = boardLocal.x + (g - (glyphs - 1) * 0.5f) * step;
                var h = 0.34f + Hash(seed + g * 3) * 0.34f;
                // Baseline connector + vertical ascender.
                batch.AddBox(neon,
                    centre + rotation * new Vector3(x, boardLocal.y - 0.18f, boardLocal.z),
                    new Vector3(step * 0.92f, 0.09f, 0.07f), rotation);
                batch.AddBox(neon,
                    centre + rotation * new Vector3(x + step * 0.28f, boardLocal.y - 0.18f + h * 0.5f, boardLocal.z),
                    new Vector3(0.09f, h, 0.07f), rotation);
                // Bowl curve hint + dot above/below, alternating.
                if (Hash(seed + g * 3 + 1) > 0.4f)
                    batch.AddBox(neon,
                        centre + rotation * new Vector3(x - step * 0.1f, boardLocal.y - 0.02f, boardLocal.z),
                        new Vector3(step * 0.42f, 0.09f, 0.07f),
                        rotation * Quaternion.Euler(0f, 0f, 24f));
                if (Hash(seed + g * 3 + 2) > 0.45f)
                    batch.AddBox(neon,
                        centre + rotation * new Vector3(x, boardLocal.y + 0.34f, boardLocal.z),
                        new Vector3(0.13f, 0.13f, 0.07f),
                        rotation * Quaternion.Euler(0f, 0f, 45f));
            }
        }

        // ------------------------------------------------------------------
        // Cafes, kiosks, planters, reflector posts, tram stop.
        // Q1: everything here stands behind the guardrail back (9.8 m)
        // by full footprint, clearance-checked against the centreline
        // polyline (inside-corner placements that would intrude on the
        // adjacent segment are skipped). Solid props get exact-extent
        // colliders; tables/chairs/posts are decorative behind the rail.
        // ------------------------------------------------------------------

        private static void BuildCafesAndStreetFurniture(
            MeshBatch batch, Palette p, Transform root, Vector3[] route, Frame[] frames)
        {
            for (var i = 0; i < route.Length; i++)
            {
                var point = route[i];
                var right = frames[i].Right;
                var tangent = frames[i].Tangent;
                var rot = Quaternion.LookRotation(tangent);

                // Cafe cluster on alternating sidewalks behind the
                // guardrail: round tables, chairs, umbrella, planter
                // hedge. Skipped at checkpoint gates (pylon footprint)
                // and where the corner geometry would pull any part of
                // the cluster inside the corridor.
                if (i % 4 == 2 && i % CheckpointGateEvery != 0)
                {
                    var side = i % 8 == 2 ? 1f : -1f;
                    var hedgeCentre = At(point, right,
                        side * CafeHedgeLateralMeters, SidewalkY);
                    var cafeClear = FootprintClear(hedgeCentre, rot, 0.375f, 3.95f, route);
                    for (var t = -1; t <= 1 && cafeClear; t++)
                        cafeClear = ClearOfCorridor(
                            At(point + tangent * (t * 2.6f), right,
                                side * CafeLateralMeters, SidewalkY), route, 0.55f);
                    if (cafeClear)
                    {
                    for (var t = -1; t <= 1; t++)
                    {
                        var table = At(point + tangent * (t * 2.6f), right,
                            side * CafeLateralMeters, SidewalkY);
                        batch.AddCylinder(p.LampIron, table, table + Vector3.up * 0.72f, 0.07f, 6);
                        batch.AddCylinder(p.CafeTable, table + Vector3.up * 0.72f,
                            table + Vector3.up * 0.8f, 0.55f, 12);
                        batch.AddBox(p.LampGlow, table + Vector3.up * 0.95f,
                            new Vector3(0.16f, 0.24f, 0.16f), Quaternion.identity);
                        foreach (var c in new[] { -1f, 1f })
                        {
                            var chair = table + tangent * (c * 0.95f);
                            batch.AddBox(p.BenchMetal, chair + Vector3.up * 0.46f,
                                new Vector3(0.48f, 0.08f, 0.48f), rot);
                            batch.AddBox(p.BenchMetal,
                                chair + tangent * (c * 0.26f) + Vector3.up * 0.78f,
                                new Vector3(0.48f, 0.62f, 0.07f), rot);
                            batch.AddBox(p.LampIron, chair + Vector3.up * 0.22f,
                                new Vector3(0.42f, 0.44f, 0.42f), rot);
                        }
                    }
                    var umbrellaBase = At(point, right,
                        side * CafeLateralMeters, SidewalkY);
                    batch.AddCylinder(p.LampIron, umbrellaBase,
                        umbrellaBase + Vector3.up * 2.7f, 0.06f, 6);
                    // Canopy overhead at 2.75 m, radius trimmed so its
                    // edge stays behind the guardrail face.
                    batch.AddCone(i % 16 == 2 ? p.AwningRed : p.AwningTeal,
                        umbrellaBase + Vector3.up * 2.45f, 1.5f, 0.75f, 10);
                    // Planter hedge row edging the cafe, with colliders
                    // matching the hedge and planter boxes exactly.
                    batch.AddBox(p.Hedge, hedgeCentre + Vector3.up * 0.42f,
                        new Vector3(0.55f, 0.85f, 7.6f), rot);
                    batch.AddBox(p.PlazaStone, hedgeCentre + Vector3.up * 0.12f,
                        new Vector3(0.75f, 0.24f, 7.9f), rot);
                    AddPropCollider(root, "Downtown Cafe Hedge Collision",
                        hedgeCentre + Vector3.up * 0.42f,
                        new Vector3(0.55f, 0.85f, 7.6f), rot);
                    AddPropCollider(root, "Downtown Cafe Planter Collision",
                        hedgeCentre + Vector3.up * 0.12f,
                        new Vector3(0.75f, 0.24f, 7.9f), rot);
                    }
                }

                // Street trees in square planters on the other cadence,
                // behind the guardrail (fronds are overhead). Skipped at
                // checkpoint gates (pylon footprint).
                if (i % 4 == 0 && i % CheckpointGateEvery != 0)
                {
                    var side = i % 8 == 0 ? -1f : 1f;
                    var basePoint = At(point, right,
                        side * TreePlanterLateralMeters, SidewalkY);
                    if (FootprintClear(basePoint, rot, 0.75f, 0.75f, route))
                    {
                        batch.AddBox(p.PlazaStone, basePoint + Vector3.up * 0.3f,
                            new Vector3(1.5f, 0.6f, 1.5f), rot);
                        AddPropCollider(root, "Downtown Tree Planter Collision",
                            basePoint + Vector3.up * 0.3f,
                            new Vector3(1.5f, 0.6f, 1.5f), rot);
                        Palm(batch, p, basePoint + Vector3.up * 0.55f, 2300 + i * 7, 0.82f);
                    }
                }

                // Reflector posts behind the guardrail, both sides.
                // (Pre-Q1 bollards stood at 8.05 m, inside the shoulder;
                // the guardrail replaces that line.) Decorative: no
                // collider, full extent behind the rail back.
                if (i % 4 == 1)
                {
                    foreach (var side in new[] { 1f, -1f })
                    {
                        var post = At(point, right,
                            side * ReflectorPostLateralMeters, SidewalkY);
                        if (!ClearOfCorridor(post, route, 0.115f)) continue;
                        if (TryParkedCar(i, route, frames,
                                out var parkedSide, out _, out _, out _, out _) &&
                            parkedSide == side)
                            continue;
                        batch.AddCylinder(p.LampIron, post,
                            post + Vector3.up * 1.25f, 0.09f, 8);
                        batch.AddCylinder(p.LampGlow, post + Vector3.up * 0.95f,
                            post + Vector3.up * 1.25f, 0.115f, 8);
                    }
                }

                // Newspaper kiosk every ~12 samples, alternating sides,
                // behind the guardrail. Cadence shifted off the
                // checkpoint-gate samples so it never shares a footprint
                // with a gate pylon. Awning/sign are overhead (>= 2.67 m).
                if (i % 12 == 5)
                {
                    var side = i % 24 == 5 ? 1f : -1f;
                    var kiosk = At(point, right, side * KioskLateralMeters, SidewalkY);
                    var kioskRot = Quaternion.LookRotation(-right * side);
                    if (FootprintClear(kiosk, kioskRot, 1.55f, 1.25f, route))
                    {
                    batch.AddBox(p.KioskBody, kiosk + Vector3.up * 1.25f,
                        new Vector3(2.6f, 2.5f, 1.9f), kioskRot);
                    batch.AddBox(p.ShopGlow,
                        kiosk + kioskRot * new Vector3(0f, 1.45f, 0.98f),
                        new Vector3(2.2f, 1.5f, 0.1f), kioskRot);
                    batch.AddBox(p.AwningTeal, kiosk + Vector3.up * 2.75f,
                        new Vector3(3.1f, 0.16f, 2.5f), kioskRot);
                    batch.AddBox(p.NeonSigns[(i / 12) % p.NeonSigns.Length],
                        kiosk + kioskRot * new Vector3(0f, 2.95f, 0.9f),
                        new Vector3(2.4f, 0.42f, 0.12f), kioskRot);
                    for (var mag = 0; mag < 5; mag++)
                        batch.AddBox(p.NeonSigns[mag % p.NeonSigns.Length],
                            kiosk + kioskRot * new Vector3(-0.9f + mag * 0.45f, 0.85f, 1.02f),
                            new Vector3(0.36f, 0.52f, 0.05f), kioskRot);
                    // Collider matches the kiosk body box exactly.
                    AddPropCollider(root, "Downtown Kiosk Collision",
                        kiosk + Vector3.up * 1.25f,
                        new Vector3(2.6f, 2.5f, 1.9f), kioskRot);
                    }
                }
            }

            // Tram stop shelter on the eastern avenue (sample 23, clear
            // of the lamp/cafe/tree cadences), behind the guardrail:
            // roof edge at 10.6 m, glass/bench further back.
            var stopIndex = 23 % route.Length;
            var stopPoint = route[stopIndex];
            var stopRight = frames[stopIndex].Right;
            var stopTangent = frames[stopIndex].Tangent;
            var shelter = At(stopPoint, stopRight, -TramShelterLateralMeters, SidewalkY);
            var shelterRot = Quaternion.LookRotation(stopTangent);
            foreach (var end in new[] { -1f, 1f })
                batch.AddCylinder(p.LampIron,
                    shelter + stopTangent * (end * 3.2f),
                    shelter + stopTangent * (end * 3.2f) + Vector3.up * 2.9f, 0.09f, 7);
            batch.AddBox(p.BridgeSteel, shelter + Vector3.up * 3.0f,
                new Vector3(2.0f, 0.16f, 7.6f), shelterRot);
            batch.AddBox(p.CarGlass, shelter - stopRight * 0.85f + Vector3.up * 1.5f,
                new Vector3(0.08f, 1.9f, 7.2f), shelterRot);
            batch.AddBox(p.BenchMetal, shelter - stopRight * 0.45f + Vector3.up * 0.62f,
                new Vector3(0.55f, 0.12f, 6.4f), shelterRot);
            // Colliders match the glass panel and bench boxes exactly;
            // posts/roof/sign are decorative/overhead behind the rail.
            AddPropCollider(root, "Downtown Tram Shelter Glass Collision",
                shelter - stopRight * 0.85f + Vector3.up * 1.5f,
                new Vector3(0.08f, 1.9f, 7.2f), shelterRot);
            AddPropCollider(root, "Downtown Tram Shelter Bench Collision",
                shelter - stopRight * 0.45f + Vector3.up * 0.62f,
                new Vector3(0.55f, 0.12f, 6.4f), shelterRot);
            batch.AddBox(p.NeonSigns[1], shelter + Vector3.up * 3.45f,
                new Vector3(0.14f, 0.6f, 3.4f), shelterRot);
            SignStrokes(batch, p.NeonSigns[0], shelter + Vector3.up * 3.45f,
                Quaternion.LookRotation(stopRight), new Vector3(0f, 0f, 0.12f), 3.0f, 777);
        }

        // ------------------------------------------------------------------
        // Parked cars behind the guardrail
        // ------------------------------------------------------------------

        /// <summary>
        /// Deterministic parked-car placement shared by the builder and
        /// the chevron conflict check. Cars sit at lateral +/-11.25 m
        /// behind the guardrail (pre-Q1: 9.0 m, mirrors reaching 7.94 m
        /// inside the shoulder), noses alternating with traffic
        /// direction. Odd-sample cadence, staggered against the
        /// even-sample cafe/tree/gate cadences; skipped near the
        /// start/gantry, where a kiosk/lamp/shelter/catenary pole owns
        /// the same sidewalk footprint, and wherever the full footprint
        /// (mirrors included) would intrude on the corridor against an
        /// adjacent segment.
        /// </summary>
        private static bool TryParkedCar(
            int i, Vector3[] route, Frame[] frames,
            out float side, out Vector3 centre, out Quaternion rotation,
            out float length, out int seed)
        {
            side = i % 4 == 1 ? 1f : -1f;
            centre = Vector3.zero;
            rotation = Quaternion.identity;
            length = 0f;
            seed = 3400 + i * 29;
            if (i < 3 || i > 61 || i % 2 == 0) return false;
            if (Hash(seed) < 0.30f) return false;
            if (i % 12 == 5 && side == (i % 24 == 5 ? 1f : -1f)) return false; // kiosk
            if (i % 3 == 0 && side == (i % 6 == 0 ? 1f : -1f)) return false; // lamp
            if (i == 23 && side < 0f) return false; // tram shelter
            if (i % 6 == 3 && side < 0f) return false; // catenary pole
            length = 4.1f + Hash(seed + 2) * 0.7f;
            centre = At(route[i], frames[i].Right,
                side * ParkedCarLateralMeters, SidewalkY);
            var heading = frames[i].Tangent * (side > 0f ? 1f : -1f);
            rotation = Quaternion.LookRotation(heading);
            // Footprint: mirror half-width 1.06 m, bumper-to-bumper
            // length * 1.04 + 0.22 m.
            return FootprintClear(centre, rotation, 1.06f,
                length * 0.52f + 0.11f, route);
        }

        private static void BuildParkedCars(
            MeshBatch batch, Palette p, Transform root, Vector3[] route, Frame[] frames)
        {
            for (var i = 3; i < route.Length; i += 2)
            {
                if (!TryParkedCar(i, route, frames,
                        out _, out var centre, out var rotation,
                        out var length, out var seed))
                    continue;
                ParkedCar(batch, p, centre, rotation, seed);
                // Colliders match the visible extent: main body box
                // (width 1.78 m, roof top 1.49 m, bumper to bumper) plus
                // the mirror band at its exact height/width.
                AddPropCollider(root, "Downtown Parked Car Collision",
                    centre + Vector3.up * 0.745f,
                    new Vector3(1.78f, 1.49f, length * 1.04f + 0.22f), rotation);
                AddPropCollider(root, "Downtown Parked Car Mirror Collision",
                    centre + rotation * new Vector3(0f, 1.12f, length * 0.16f),
                    new Vector3(2.12f, 0.16f, 0.1f), rotation);
            }
        }

        private static void ParkedCar(
            MeshBatch batch, Palette p, Vector3 centre, Quaternion rotation, int seed)
        {
            var paint = p.CarPaints[Mathf.FloorToInt(Hash(seed + 1) * p.CarPaints.Length) % p.CarPaints.Length];
            var length = 4.1f + Hash(seed + 2) * 0.7f;
            // Lower body, cabin, glass band, roof.
            batch.AddBox(paint, centre + Vector3.up * 0.52f,
                new Vector3(1.78f, 0.62f, length), rotation);
            batch.AddBox(paint, centre + rotation * new Vector3(0f, 0.86f, length * 0.36f),
                new Vector3(1.7f, 0.34f, length * 0.24f),
                rotation * Quaternion.Euler(-10f, 0f, 0f));
            batch.AddBox(p.CarGlass, centre + rotation * new Vector3(0f, 1.08f, -length * 0.04f),
                new Vector3(1.62f, 0.55f, length * 0.5f), rotation);
            batch.AddBox(paint, centre + rotation * new Vector3(0f, 1.42f, -length * 0.04f),
                new Vector3(1.56f, 0.14f, length * 0.44f), rotation);
            // Wheels, bumpers, lights, mirrors.
            foreach (var wx in new[] { -0.82f, 0.82f })
            {
                foreach (var wz in new[] { -0.34f, 0.34f })
                {
                    var wheel = centre + rotation * new Vector3(wx, 0.34f, wz * length);
                    var axle = rotation * Vector3.right;
                    batch.AddCylinder(p.Tyre, wheel - axle * 0.11f, wheel + axle * 0.11f, 0.34f, 12);
                    batch.AddCylinder(p.Hubcap, wheel + axle * (wx > 0f ? 0.10f : -0.13f),
                        wheel + axle * (wx > 0f ? 0.14f : -0.09f), 0.17f, 10);
                }
            }
            batch.AddBox(p.DrainDark, centre + rotation * new Vector3(0f, 0.38f, length * 0.52f),
                new Vector3(1.8f, 0.3f, 0.22f), rotation);
            batch.AddBox(p.DrainDark, centre + rotation * new Vector3(0f, 0.38f, -length * 0.52f),
                new Vector3(1.8f, 0.3f, 0.22f), rotation);
            foreach (var lx in new[] { -0.58f, 0.58f })
            {
                batch.AddBox(p.Headlamp,
                    centre + rotation * new Vector3(lx, 0.68f, length * 0.505f),
                    new Vector3(0.42f, 0.2f, 0.08f), rotation);
                batch.AddBox(p.Taillamp,
                    centre + rotation * new Vector3(lx, 0.72f, -length * 0.505f),
                    new Vector3(0.42f, 0.18f, 0.08f), rotation);
                batch.AddBox(paint,
                    centre + rotation * new Vector3(lx * 1.62f, 1.12f, length * 0.16f),
                    new Vector3(0.24f, 0.16f, 0.1f), rotation);
            }
        }

        // ------------------------------------------------------------------
        // Warm lamps, tram catenary, chevrons. Q1: poles/boards stand
        // behind the guardrail back by full extent, clearance-checked;
        // arms, lanterns and the contact wire are overhead (>= 5.8 m).
        // Decorative behind the rail: no colliders.
        // ------------------------------------------------------------------

        /// <summary>
        /// True when another sidewalk prop cadence owns sample i on this
        /// side, so a chevron board would share its footprint.
        /// </summary>
        private static bool SidewalkOccupied(
            int i, float side, Vector3[] route, Frame[] frames)
        {
            if (i % 4 == 2 && side == (i % 8 == 2 ? 1f : -1f)) return true; // cafe
            if (i % 4 == 0 && side == (i % 8 == 0 ? -1f : 1f)) return true; // tree
            if (i % 12 == 5 && side == (i % 24 == 5 ? 1f : -1f)) return true; // kiosk
            if (i % 3 == 0 && side == (i % 6 == 0 ? 1f : -1f)) return true; // lamp
            return TryParkedCar(i, route, frames,
                       out var parkedSide, out _, out _, out _, out _) &&
                   parkedSide == side;
        }

        private static void BuildLampsAndCatenary(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            Vector3? prevWireTop = null;
            for (var i = 0; i < route.Length; i++)
            {
                var point = route[i];
                var right = frames[i].Right;
                var tangent = frames[i].Tangent;

                // Ornate warm lamps alternating sides every 3 samples
                // behind the guardrail: dense emissive lanterns, real
                // lights only at the budgeted practicals. Skipped where
                // a cafe/tree owns the footprint or the corner geometry
                // would pull the base inside the corridor.
                if (i % 3 == 0)
                {
                    var side = i % 6 == 0 ? 1f : -1f;
                    var cafeHere = i % 4 == 2 && side == (i % 8 == 2 ? 1f : -1f);
                    var treeHere = i % 4 == 0 && side == (i % 8 == 0 ? -1f : 1f);
                    var lampBase = At(point, right,
                        side * LampLateralMeters, SidewalkY);
                    if (!cafeHere && !treeHere &&
                        ClearOfCorridor(lampBase, route, 0.32f))
                        Lamp(batch, p, lampBase, tangent, side);
                }

                // Tram catenary: pole behind the guardrail on the tram
                // side every 6 samples, bracket arm over the rails,
                // contact wire beamed between consecutive wire points
                // (closed loop, overhead at 6.05 m). A pole whose base
                // would intrude at a tight corner is skipped; the wire
                // run stays continuous through its wire point.
                if (i % 6 == 3)
                {
                    var poleBase = At(point, right,
                        -CatenaryPoleLateralMeters, SidewalkY);
                    var wirePoint = At(point, right, -3.3f, 6.05f);
                    if (ClearOfCorridor(poleBase, route, 0.3f))
                    {
                        var poleTop = poleBase + Vector3.up * 6.4f;
                        batch.AddCylinder(p.LampIron, poleBase, poleBase + Vector3.up * 0.6f, 0.3f, 8);
                        batch.AddCylinder(p.LampIron, poleBase + Vector3.up * 0.5f, poleTop, 0.1f, 7);
                        batch.AddBeam(p.LampIron, poleTop, wirePoint + Vector3.up * 0.35f, 0.07f);
                        batch.AddBeam(p.LampIron, poleBase + Vector3.up * 4.6f,
                            wirePoint + Vector3.up * 0.35f, 0.05f);
                        batch.AddCylinder(p.LampIron, wirePoint + Vector3.up * 0.35f,
                            wirePoint, 0.035f, 5);
                    }
                    if (prevWireTop.HasValue)
                        batch.AddBeam(p.CatenaryWire, prevWireTop.Value, wirePoint, 0.035f);
                    prevWireTop = wirePoint;
                }

                // Chevron boards behind the guardrail on the outside of
                // corners (turn > 12 degrees, board enlarged for
                // readability at speed), facing oncoming traffic.
                // Skipped where another sidewalk prop owns the footprint
                // or the board ends would intrude on an adjacent segment.
                var prev = route[(i - 1 + route.Length) % route.Length];
                var next = route[(i + 1) % route.Length];
                var turn = Vector3.Cross(point - prev, next - point).y;
                if (Vector3.Angle(point - prev, next - point) > 12f)
                {
                    var outside = turn > 0f ? 1f : -1f;
                    var board = At(point, right,
                        outside * ChevronLateralMeters, SidewalkY);
                    var boardClear =
                        ClearOfCorridor(board, route, 0.1f) &&
                        ClearOfCorridor(board + right * 1.3f, route, 0.1f) &&
                        ClearOfCorridor(board - right * 1.3f, route, 0.1f) &&
                        !SidewalkOccupied(i, outside, route, frames);
                    if (boardClear)
                    {
                        var boardRot = Quaternion.LookRotation(-tangent);
                        batch.AddCylinder(p.LampIron, board,
                            board + Vector3.up * 1.7f, 0.07f, 6);
                        batch.AddBox(p.ChevronBoard, board + Vector3.up * 2.1f,
                            new Vector3(2.6f, 1.0f, 0.12f), boardRot);
                        for (var bar = -1; bar <= 1; bar++)
                        {
                            var barPos = board + right * (bar * 0.72f)
                                         + Vector3.up * 2.1f - tangent * 0.09f;
                            batch.AddBox(p.ChevronBar, barPos,
                                new Vector3(0.34f, 1.1f, 0.06f),
                                boardRot * Quaternion.Euler(0f, 0f, outside * 38f));
                        }
                    }
                }
            }
            // Close the catenary wire loop back to the first pole.
            if (prevWireTop.HasValue)
            {
                var first = At(route[3], frames[3].Right, -3.3f, 6.05f);
                batch.AddBeam(p.CatenaryWire, prevWireTop.Value, first, 0.035f);
            }
        }

        private static void Lamp(
            MeshBatch batch, Palette p, Vector3 basePoint, Vector3 tangent, float side)
        {
            var top = basePoint + Vector3.up * 5.6f;
            batch.AddCylinder(p.LampIron, basePoint, basePoint + Vector3.up * 0.55f, 0.32f, 8);
            batch.AddCylinder(p.LampIron, basePoint + Vector3.up * 0.45f, top, 0.09f, 7);
            batch.AddCylinder(p.LampIron, basePoint + Vector3.up * 2.7f,
                basePoint + Vector3.up * 2.95f, 0.17f, 7);
            var armDir = Vector3.Cross(Vector3.up, tangent).normalized * -side;
            foreach (var dirSign in new[] { 1f, -1f })
            {
                var lantern = top + armDir * (0.9f * dirSign) + Vector3.up * 0.28f;
                batch.AddBeam(p.LampIron, top + Vector3.up * 0.6f, lantern + Vector3.up * 0.38f, 0.07f);
                batch.AddBox(p.LampGlow, lantern, new Vector3(0.36f, 0.5f, 0.36f), Quaternion.identity);
                batch.AddCone(p.LampIron, lantern + Vector3.up * 0.25f, 0.36f, 0.36f, 6);
            }
            batch.AddBox(p.LampGlow, top + Vector3.up * 0.92f,
                new Vector3(0.24f, 0.32f, 0.24f), Quaternion.identity);
            // Warm light pool decal on the pavement under the lamp,
            // kept behind the guardrail face.
            batch.AddDisc(p.LightPool, basePoint + Vector3.up * 0.04f, 2.0f, Vector3.up, 18);
        }

        private static void Palm(MeshBatch batch, Palette p, Vector3 basePoint, int seed, float scale)
        {
            var lean = (Hash(seed) - 0.5f) * 0.2f;
            var leanDir = new Vector3(lean, 1f, (Hash(seed + 1) - 0.5f) * 0.2f).normalized;
            var height = (5.2f + Hash(seed + 2) * 1.6f) * scale;
            var crown = basePoint + leanDir * height;
            for (var s = 0; s < 4; s++)
            {
                var from = basePoint + leanDir * (height * s / 4f);
                var to = basePoint + leanDir * (height * (s + 1) / 4f);
                var radius = Mathf.Lerp(0.23f, 0.12f, s / 4f) * scale;
                batch.AddCylinder(p.PalmTrunk, from, to, radius, 7);
                batch.AddCylinder(p.PalmTrunkDark, to - leanDir * 0.09f, to + leanDir * 0.09f,
                    radius * 1.18f, 7);
            }
            for (var tier = 0; tier < 2; tier++)
            {
                var fronds = tier == 0 ? 8 : 6;
                var lift = tier == 0 ? 0.55f : 0.05f;
                var length = (tier == 0 ? 2.6f : 3.2f) * scale;
                for (var f = 0; f < fronds; f++)
                {
                    var angle = (f + tier * 0.5f) / fronds * Mathf.PI * 2f + Hash(seed + 4) * 0.6f;
                    var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var sideVec = new Vector3(-dir.z, 0f, dir.x);
                    var mid = crown + dir * (length * 0.55f) + Vector3.up * lift;
                    var tip = crown + dir * length + Vector3.up * (lift - 1.15f);
                    var mat = (f + tier) % 3 == 0 ? p.PalmFrondLight : p.PalmFrond;
                    batch.AddTri(mat, crown + sideVec * 0.16f, crown - sideVec * 0.16f, mid, true);
                    batch.AddTri(mat, mid + sideVec * 0.3f, mid - sideVec * 0.3f, tip, true);
                }
            }
        }

        // ------------------------------------------------------------------
        // Far skyline backdrop ring
        // ------------------------------------------------------------------

        private static void BuildSkylineBackdrop(MeshBatch batch, Palette p, Vector3[] route)
        {
            // Silhouette towers with sparse lit windows on a wide ring, so
            // every street vista ends in city, not void. Fog softens them.
            for (var i = 0; i < 44; i++)
            {
                var angle = i / 44f * Mathf.PI * 2f + Hash(12000 + i) * 0.08f;
                var radius = 185f + Hash(12100 + i) * 55f;
                var centre = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (MinRouteDistance(centre, route) < 95f) continue;
                var width = 18f + Hash(12200 + i) * 16f;
                var height = 34f + Hash(12300 + i) * 42f;
                var rotation = Quaternion.LookRotation(-centre.normalized);
                batch.AddBox(p.SkylineSilhouette, centre + Vector3.up * (height * 0.5f),
                    new Vector3(width, height, 16f), rotation);
                batch.AddBox(p.SkylineSilhouette, centre + Vector3.up * (height + 1.2f),
                    new Vector3(width * 0.5f, 2.4f, 10f), rotation);
                if (Hash(12400 + i) > 0.6f)
                    batch.AddBox(p.StartRed, centre + Vector3.up * (height + 3.2f),
                        new Vector3(0.5f, 0.5f, 0.5f), Quaternion.identity);
                for (var w = 0; w < 26; w++)
                {
                    var wseed = 12500 + i * 61 + w * 7;
                    if (Hash(wseed) < 0.45f) continue;
                    var local = new Vector3(
                        (Hash(wseed + 1) - 0.5f) * width * 0.85f,
                        4f + Hash(wseed + 2) * (height - 7f),
                        8.08f);
                    batch.AddBox(Hash(wseed + 3) > 0.85f ? p.WindowCyan : p.WindowDim,
                        centre + rotation * local, new Vector3(1.2f, 1.6f, 0.12f), rotation);
                }
            }
            // Moon disc high over the northern rooftops.
            batch.AddDisc(p.MoonDisc, new Vector3(-120f, 105f, 210f), 9f,
                new Vector3(0.35f, -0.3f, -1f), 24);
        }

        // ------------------------------------------------------------------
        // Checkpoint gates, start gantry, painted rival grid.
        // Q1: pylons/towers stand behind the guardrail back by full
        // footprint (pre-Q1 gate pylons at 8.6 m and gantry towers at
        // 9.2 m were inside the shoulder), pushed further out where a
        // tight corner requires it; lintels/banners span pylon to pylon
        // overhead with soffits above 5.4 m. Exact-extent colliders on
        // shafts, caps and tower legs.
        // ------------------------------------------------------------------

        /// <summary>
        /// Smallest lateral at or beyond startLateral whose footprint
        /// clears the corridor, stepping outward at tight corners.
        /// </summary>
        private static float ClearLateral(
            Vector3 point, Vector3 right, float side, float startLateral,
            Quaternion rotation, float halfX, float halfZ, Vector3[] route)
        {
            var lateral = startLateral;
            while (lateral < 12.5f &&
                   !FootprintClear(At(point, right, side * lateral, SidewalkY),
                       rotation, halfX, halfZ, route))
                lateral += 0.2f;
            return lateral;
        }

        private static void BuildGatesAndGantry(
            MeshBatch batch, Palette p, Transform root, Vector3[] route, Frame[] frames)
        {
            foreach (var index in CheckpointGateIndices())
            {
                if (index == 0) continue; // start gantry below
                var point = route[index];
                var right = frames[index].Right;
                var rot = Quaternion.LookRotation(frames[index].Tangent);
                var laterals = new float[2];
                for (var s = 0; s < 2; s++)
                {
                    var side = s == 0 ? -1f : 1f;
                    laterals[s] = ClearLateral(point, right, side,
                        GatePylonLateralMeters, rot, 0.4f, 0.4f, route);
                    var pylonBase = At(point, right, side * laterals[s], SidewalkY);
                    batch.AddBox(p.GatePylon, pylonBase + Vector3.up * 3.1f,
                        new Vector3(0.55f, 6.2f, 0.55f), rot);
                    batch.AddBox(p.GateGold, pylonBase + Vector3.up * 6.45f,
                        new Vector3(0.8f, 0.5f, 0.8f), rot);
                    batch.AddBox(p.GateTeal, pylonBase + Vector3.up * 4.6f,
                        new Vector3(0.62f, 1.7f, 0.62f), rot);
                    // Shaft collider matches the teal band width (the
                    // widest shaft section); cap collider matches the
                    // gold cap box exactly.
                    AddPropCollider(root, "Downtown Gate Pylon Collision",
                        pylonBase + Vector3.up * 3.1f,
                        new Vector3(0.62f, 6.2f, 0.62f), rot);
                    AddPropCollider(root, "Downtown Gate Cap Collision",
                        pylonBase + Vector3.up * 6.45f,
                        new Vector3(0.8f, 0.5f, 0.8f), rot);
                }
                var lintelCentre = point + right * ((laterals[1] - laterals[0]) * 0.5f);
                batch.AddBox(p.GatePylon, lintelCentre + Vector3.up * 6.7f,
                    new Vector3(laterals[0] + laterals[1] + 0.8f, 0.5f, 0.5f), rot);
                var bannerY = CheckpointBannerBottomMeters + 0.5f;
                batch.AddBox(p.BannerPanel, point + Vector3.up * bannerY,
                    new Vector3(11.5f, 1.0f, 0.2f), rot);
                SignStrokes(batch, p.GateTeal, point + Vector3.up * bannerY,
                    Quaternion.LookRotation(-frames[index].Tangent),
                    new Vector3(0f, 0f, 0.16f), 9.5f, 500 + index);
            }

            // Start/finish gantry: lattice towers, banner with signage
            // strokes, five start-light discs, chequered line, and painted
            // grid slots matching TrackRuntime.GridPosition offsets
            // (index * 5 m behind, +/-2.2 m lateral) for player + rivals.
            var start = route[0];
            var startRight = frames[0].Right;
            var startTangent = frames[0].Tangent;
            var startRot = Quaternion.LookRotation(startTangent);
            var towerLaterals = new float[2];
            for (var s = 0; s < 2; s++)
            {
                var side = s == 0 ? -1f : 1f;
                towerLaterals[s] = ClearLateral(start, startRight, side,
                    GantryTowerLateralMeters, startRot, 0.475f, 0.8f, route);
                var towerBase = At(start, startRight,
                    side * towerLaterals[s], SidewalkY);
                foreach (var leg in new[] { -0.55f, 0.55f })
                {
                    batch.AddBox(p.GatePylon,
                        towerBase + startTangent * leg + Vector3.up * 4.1f,
                        new Vector3(0.42f, 8.2f, 0.42f), startRot);
                    AddPropCollider(root, "Downtown Gantry Leg Collision",
                        towerBase + startTangent * leg + Vector3.up * 4.1f,
                        new Vector3(0.42f, 8.2f, 0.42f), startRot);
                }
                for (var brace = 0; brace < 4; brace++)
                {
                    var y = 1.2f + brace * 1.9f;
                    batch.AddBeam(p.GatePylon,
                        towerBase - startTangent * 0.55f + Vector3.up * y,
                        towerBase + startTangent * 0.55f + Vector3.up * (y + 1.6f), 0.14f);
                    batch.AddBeam(p.GatePylon,
                        towerBase + startTangent * 0.55f + Vector3.up * y,
                        towerBase - startTangent * 0.55f + Vector3.up * (y + 1.6f), 0.14f);
                }
                batch.AddBox(p.GateGold, towerBase + Vector3.up * 8.5f,
                    new Vector3(0.95f, 0.75f, 1.6f), startRot);
                AddPropCollider(root, "Downtown Gantry Cap Collision",
                    towerBase + Vector3.up * 8.5f,
                    new Vector3(0.95f, 0.75f, 1.6f), startRot);
                batch.AddBox(p.NeonSigns[side > 0f ? 0 : 2],
                    towerBase + Vector3.up * 5.4f - startTangent * 0.62f,
                    new Vector3(0.7f, 3.4f, 0.14f), startRot);
            }
            // Beam/banner span tower to tower; banner soffit at
            // StartBannerBottomMeters, clear of car and chase camera.
            var bannerCentre = start
                + startRight * ((towerLaterals[1] - towerLaterals[0]) * 0.5f)
                + Vector3.up * (StartBannerBottomMeters + 0.825f + 1.1f);
            batch.AddBox(p.GatePylon, bannerCentre,
                new Vector3(towerLaterals[0] + towerLaterals[1] + 0.95f, 0.55f, 0.55f),
                startRot);
            batch.AddBox(p.BannerPanel, bannerCentre - Vector3.up * 1.1f,
                new Vector3(15.6f, 1.65f, 0.22f), startRot);
            batch.AddBox(p.GateTeal, bannerCentre - Vector3.up * 0.44f,
                new Vector3(15.6f, 0.3f, 0.26f), startRot);
            batch.AddBox(p.GateGold, bannerCentre - Vector3.up * 1.76f,
                new Vector3(15.6f, 0.3f, 0.26f), startRot);
            SignStrokes(batch, p.GateGold, bannerCentre - Vector3.up * 1.1f,
                Quaternion.LookRotation(-startTangent),
                new Vector3(0f, 0f, 0.18f), 13.5f, 4242);
            for (var l = 0; l < 5; l++)
            {
                var disc = start + startRight * ((l - 2) * 1.7f) + Vector3.up * 6.15f;
                batch.AddDisc(l < 3 ? p.StartRed : p.StartGreen, disc, 0.34f, -startTangent, 14);
                batch.AddBox(p.GatePylon, disc + Vector3.up * 0.55f,
                    new Vector3(0.16f, 0.8f, 0.16f), startRot);
            }
            for (var row = 0; row < 2; row++)
            {
                for (var col = 0; col < 14; col++)
                {
                    var mat = (row + col) % 2 == 0 ? p.EdgeLine : p.DrainDark;
                    var cell = start + startRight * (-6.5f + col) + startTangent * (row - 0.5f);
                    cell.y = RoadSurfaceY + 0.06f;
                    batch.AddBox(mat, cell, new Vector3(0.98f, 0.03f, 0.98f), startRot);
                }
            }
            // Painted grid slots (player + up to 5 rivals; RivalCount = 3).
            for (var slot = 0; slot < 6; slot++)
            {
                var slotCentre = start - startTangent * (slot * 5f + 2.5f)
                                 + startRight * ((slot % 2 == 0 ? -1f : 1f) * 2.2f);
                slotCentre.y = RoadSurfaceY + 0.045f;
                foreach (var edge in new[] { -1.15f, 1.15f })
                    batch.AddBox(p.EdgeLine, slotCentre + startRight * edge,
                        new Vector3(0.18f, 0.025f, 4.6f), startRot);
                batch.AddBox(p.EdgeLine, slotCentre - startTangent * 2.3f,
                    new Vector3(2.48f, 0.025f, 0.18f), startRot);
            }
        }

        // ------------------------------------------------------------------
        // Waypoints, collision, practical lights
        // ------------------------------------------------------------------

        private static void BuildWaypointsAndCollision(
            Transform root, TrackRuntime track, Vector3[] route, Frame[] frames)
        {
            // Land collider so nothing falls through outside the road ribbon.
            var ground = new GameObject("Downtown Ground Collision");
            ground.transform.SetParent(root, false);
            ground.transform.position = new Vector3(0f, -0.3f, 0f);
            var groundCollider = ground.AddComponent<BoxCollider>();
            groundCollider.size = new Vector3(340f, 0.6f, 340f);

            for (var i = 0; i < route.Length; i++)
            {
                var waypoint = new GameObject($"Waypoint {i:00}").transform;
                waypoint.SetParent(root, false);
                waypoint.SetPositionAndRotation(
                    route[i] + Vector3.up * 0.3f,
                    Quaternion.LookRotation(frames[i].Tangent));
                track.Waypoints.Add(waypoint);

                // Road collision slab per segment, same heights as the
                // Cairo track (top at 0.20 m) so car grounding is
                // unchanged. Width covers the drivable asphalt plus both
                // 2.5 m shoulders up to the guardrail back (19.6 m), so
                // a car using the shoulder stays supported until it
                // reaches the rail face at 9.5 m.
                var j = (i + 1) % route.Length;
                var centre = (route[i] + route[j]) * 0.5f;
                var direction = route[j] - route[i];
                var length = direction.magnitude;
                var collision = new GameObject($"Downtown Road Collision {i:00}");
                collision.transform.SetParent(root, false);
                collision.transform.SetPositionAndRotation(
                    centre + Vector3.up * 0.06f,
                    Quaternion.LookRotation(direction.normalized));
                var collider = collision.AddComponent<BoxCollider>();
                collider.size = new Vector3(RoadCollisionWidthMeters, 0.28f, length + 0.6f);
            }
        }

        private static void BuildPracticalLights(Transform root, Vector3[] route, Frame[] frames)
        {
            // Seven warm vertex-rendered practicals: start gantry, SE
            // corner, tram avenue, NE corner, north dip, west dog-leg,
            // SW corner. Inside the Low tier budget (8 enabled);
            // CairoNightLightingPass re-budgets and may promote the
            // nearest to per-pixel.
            var indices = new[] { 0, 15, 24, 33, 40, 54, 63 };
            for (var i = 0; i < indices.Length; i++)
            {
                var index = indices[i] % route.Length;
                var side = i % 2 == 0 ? 1f : -1f;
                var position = At(route[index], frames[index].Right, side * LampLateralMeters, 5.8f);
                var host = new GameObject($"Downtown Practical Light {i:00}");
                host.transform.SetParent(root, false);
                host.transform.position = position;
                var light = host.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.70f, 0.40f);
                light.intensity = 1.4f;
                light.range = 32f;
                light.shadows = LightShadows.None;
                light.renderMode = LightRenderMode.ForceVertex;
            }
        }

        // ------------------------------------------------------------------
        // Palette (shared cached materials via RuntimeMaterials)
        // ------------------------------------------------------------------

        private sealed class Palette
        {
            public readonly Material Asphalt = Pbr("DowntownRoadPbr",
                new Color(0.15f, 0.16f, 0.21f), PbrSurface.WetRoad,
                StageGraphicsProfiles.ForStage(StageId).RoadWetness,
                0.10f, 0.85f, Color.black, Vector2.one, 0.85f)
                ?? Lit(new Color(0.15f, 0.16f, 0.21f), 0.10f, 0.55f);
            public readonly Material Gutter = Lit(new Color(0.09f, 0.10f, 0.14f), 0.05f, 0.40f);
            public readonly Material DrainDark = Lit(new Color(0.07f, 0.08f, 0.11f), 0.30f, 0.45f);
            public readonly Material EdgeLine = Lit(new Color(0.92f, 0.90f, 0.82f), 0f, 0.35f, 0.38f);
            public readonly Material LaneLine = Lit(new Color(0.85f, 0.86f, 0.84f), 0f, 0.35f, 0.30f);
            public readonly Material CentreLine = Lit(new Color(0.98f, 0.72f, 0.20f), 0f, 0.35f, 0.55f);
            public readonly Material KerbRed = Lit(new Color(0.72f, 0.14f, 0.14f), 0.05f, 0.40f, 0.35f);
            public readonly Material Sidewalk = Lit(new Color(0.44f, 0.40f, 0.38f), 0.02f, 0.30f);
            public readonly Material SidewalkInlay = Lit(new Color(0.28f, 0.30f, 0.34f), 0.05f, 0.34f);
            public readonly Material Curb = Lit(new Color(0.56f, 0.49f, 0.43f), 0.02f, 0.32f);
            public readonly Material CityGround = Lit(new Color(0.22f, 0.20f, 0.23f), 0f, 0.16f);
            public readonly Material BlockPaving = Lit(new Color(0.34f, 0.30f, 0.30f), 0f, 0.22f);
            public readonly Material PlazaStone = Lit(new Color(0.52f, 0.46f, 0.40f), 0.03f, 0.36f);
            public readonly Material PlazaInlay = Lit(new Color(0.24f, 0.36f, 0.40f), 0.05f, 0.40f);
            public readonly Material MonumentStone = Lit(new Color(0.62f, 0.54f, 0.44f), 0.05f, 0.38f);
            public readonly Material FountainWater = Pbr("DowntownFountainPbr",
                new Color(0.20f, 0.62f, 0.78f), PbrSurface.Water, 1f,
                0f, 0.92f, new Color(0.20f, 0.62f, 0.78f) * 1.1f,
                Vector2.one, 0.9f)
                ?? Lit(new Color(0.20f, 0.62f, 0.78f), 0.4f, 0.85f, 1.1f);
            public readonly Material FountainSheet = Lit(new Color(0.45f, 0.80f, 0.92f), 0.2f, 0.8f, 0.85f);
            public readonly Material TramBed = Lit(new Color(0.12f, 0.13f, 0.17f), 0.08f, 0.42f);
            public readonly Material TramRail = Lit(new Color(0.72f, 0.76f, 0.82f), 0.85f, 0.85f, 0.25f);
            public readonly Material TramSleeper = Lit(new Color(0.16f, 0.15f, 0.16f), 0.1f, 0.35f);
            public readonly Material CatenaryWire = Lit(new Color(0.10f, 0.11f, 0.13f), 0.6f, 0.6f);
            public readonly Material LampIron = Lit(new Color(0.12f, 0.19f, 0.21f), 0.45f, 0.55f);
            public readonly Material LampGlow = Lit(new Color(1f, 0.73f, 0.37f), 0.1f, 0.7f, 2.7f);
            public readonly Material LightPool = Lit(new Color(0.98f, 0.70f, 0.36f), 0f, 0.5f, 0.32f);
            public readonly Material RailingIron = Lit(new Color(0.10f, 0.24f, 0.26f), 0.55f, 0.60f);
            public readonly Material RoofTrim = Lit(new Color(0.40f, 0.35f, 0.32f), 0.05f, 0.35f);
            public readonly Material RoofTank = Lit(new Color(0.23f, 0.25f, 0.29f), 0.35f, 0.50f);
            public readonly Material Shutter = Lit(new Color(0.16f, 0.34f, 0.30f), 0.05f, 0.36f);
            public readonly Material WindowWarm = Lit(new Color(1f, 0.72f, 0.34f), 0.1f, 0.7f, 1.9f);
            public readonly Material WindowDim = Lit(new Color(0.85f, 0.58f, 0.30f), 0.1f, 0.7f, 0.85f);
            public readonly Material WindowCyan = Lit(new Color(0.45f, 0.85f, 0.95f), 0.1f, 0.7f, 1.6f);
            public readonly Material WindowDark = Pbr("DowntownWindowGlassPbr",
                new Color(0.10f, 0.14f, 0.22f), PbrSurface.Glass, 0.6f,
                0.10f, 0.9f, Color.black, Vector2.one, 0.9f)
                ?? Lit(new Color(0.10f, 0.14f, 0.22f), 0.5f, 0.8f);
            public readonly Material ShopGlow = Lit(new Color(1f, 0.81f, 0.49f), 0.1f, 0.7f, 1.5f);
            public readonly Material SignBoard = Lit(new Color(0.08f, 0.10f, 0.16f), 0.2f, 0.5f);
            public readonly Material AwningRed = Lit(new Color(0.58f, 0.17f, 0.21f), 0f, 0.35f);
            public readonly Material AwningTeal = Lit(new Color(0.10f, 0.42f, 0.44f), 0f, 0.35f);
            public readonly Material AwningStripe = Lit(new Color(0.90f, 0.85f, 0.74f), 0f, 0.35f);
            public readonly Material DoorWood = Lit(new Color(0.34f, 0.20f, 0.12f), 0.05f, 0.40f);
            public readonly Material KioskBody = Lit(new Color(0.14f, 0.36f, 0.34f), 0.15f, 0.45f);
            public readonly Material CafeTable = Lit(new Color(0.88f, 0.86f, 0.80f), 0.1f, 0.5f);
            // Dark metal bench/chair furniture (Q1: no wood track
            // furniture; benches sit behind the guardrail/plaza).
            public readonly Material BenchMetal = Lit(new Color(0.16f, 0.24f, 0.26f), 0.45f, 0.55f);
            public readonly Material GuardrailMetal = Lit(new Color(0.14f, 0.16f, 0.19f), 0.65f, 0.55f);
            public readonly Material GuardrailConcrete = Lit(new Color(0.42f, 0.42f, 0.44f), 0.02f, 0.38f);
            public readonly Material Hedge = Lit(new Color(0.11f, 0.32f, 0.18f), 0f, 0.28f);
            public readonly Material PalmTrunk = Lit(new Color(0.38f, 0.28f, 0.20f), 0f, 0.30f);
            public readonly Material PalmTrunkDark = Lit(new Color(0.28f, 0.20f, 0.15f), 0f, 0.28f);
            public readonly Material PalmFrond = Lit(new Color(0.10f, 0.34f, 0.20f), 0f, 0.32f);
            public readonly Material PalmFrondLight = Lit(new Color(0.17f, 0.46f, 0.25f), 0f, 0.36f);
            public readonly Material BridgeSteel = Lit(new Color(0.30f, 0.38f, 0.44f), 0.55f, 0.60f);
            public readonly Material CarGlass = Pbr("DowntownGlassPbr",
                new Color(0.12f, 0.20f, 0.30f), PbrSurface.Glass, 0.5f,
                0.10f, 0.92f, Color.black, Vector2.one, 0.9f)
                ?? Lit(new Color(0.12f, 0.20f, 0.30f), 0.60f, 0.85f);
            public readonly Material Tyre = Lit(new Color(0.06f, 0.06f, 0.07f), 0f, 0.30f);
            public readonly Material Hubcap = Lit(new Color(0.66f, 0.68f, 0.72f), 0.7f, 0.75f);
            public readonly Material Headlamp = Lit(new Color(1f, 0.88f, 0.60f), 0.1f, 0.7f, 1.4f);
            public readonly Material Taillamp = Lit(new Color(0.92f, 0.14f, 0.16f), 0.1f, 0.7f, 1.5f);
            public readonly Material ChevronBoard = Lit(new Color(0.10f, 0.12f, 0.18f), 0.2f, 0.5f);
            public readonly Material ChevronBar = Lit(new Color(1f, 0.62f, 0.10f), 0.1f, 0.6f, 1.8f);
            public readonly Material SkylineSilhouette = Lit(new Color(0.15f, 0.16f, 0.29f), 0.05f, 0.30f);
            public readonly Material MoonDisc = Lit(new Color(0.92f, 0.94f, 1f), 0f, 0.2f, 1.6f);
            public readonly Material GatePylon = Lit(new Color(0.16f, 0.22f, 0.28f), 0.40f, 0.55f);
            public readonly Material GateTeal = Lit(new Color(0.10f, 0.85f, 0.85f), 0.2f, 0.8f, 2.4f);
            public readonly Material GateGold = Lit(new Color(1f, 0.66f, 0.18f), 0.2f, 0.8f, 2.4f);
            public readonly Material BannerPanel = Lit(new Color(0.36f, 0.10f, 0.24f), 0.15f, 0.50f, 0.4f);
            public readonly Material StartRed = Lit(new Color(1f, 0.16f, 0.14f), 0.1f, 0.7f, 2.6f);
            public readonly Material StartGreen = Lit(new Color(0.20f, 1f, 0.42f), 0.1f, 0.7f, 2.6f);

            public readonly Material[] Facades =
            {
                Lit(new Color(0.56f, 0.45f, 0.36f), 0.05f, 0.34f),
                Lit(new Color(0.50f, 0.41f, 0.38f), 0.05f, 0.34f),
                Lit(new Color(0.44f, 0.39f, 0.43f), 0.05f, 0.34f),
                Lit(new Color(0.60f, 0.49f, 0.38f), 0.05f, 0.34f),
                Lit(new Color(0.41f, 0.36f, 0.34f), 0.05f, 0.34f),
                Lit(new Color(0.53f, 0.40f, 0.34f), 0.05f, 0.34f)
            };

            public readonly Material[] NeonSigns =
            {
                Lit(new Color(1f, 0.30f, 0.55f), 0.2f, 0.8f, 2.6f),
                Lit(new Color(0.15f, 0.90f, 0.95f), 0.2f, 0.8f, 2.6f),
                Lit(new Color(1f, 0.68f, 0.16f), 0.2f, 0.8f, 2.6f),
                Lit(new Color(0.45f, 1f, 0.45f), 0.2f, 0.8f, 2.4f),
                Lit(new Color(0.72f, 0.38f, 1f), 0.2f, 0.8f, 2.5f)
            };

            public readonly Material[] CarPaints =
            {
                Lit(new Color(0.74f, 0.76f, 0.80f), 0.35f, 0.65f),
                Lit(new Color(0.58f, 0.16f, 0.17f), 0.35f, 0.65f),
                Lit(new Color(0.16f, 0.31f, 0.50f), 0.35f, 0.65f),
                Lit(new Color(0.82f, 0.79f, 0.70f), 0.35f, 0.65f),
                Lit(new Color(0.14f, 0.42f, 0.38f), 0.35f, 0.65f),
                Lit(new Color(0.88f, 0.58f, 0.12f), 0.35f, 0.65f)
            };

            private static Material Lit(Color color, float metallic, float smoothness, float emission = 0f) =>
                RuntimeMaterials.Lit(color, metallic, smoothness, emission);

            // Afareet/Pbr + procedural set; null (shader missing) falls
            // back to the Lit material at each call site.
            private static Material Pbr(string name, Color color, PbrSurface surface,
                float wetness, float metallic, float smoothness,
                Color emission, Vector2 tiling, float reflection) =>
                PbrMaterialFactory.Create(name, color, surface, wetness,
                    metallic, smoothness, emission, tiling, reflection);
        }

        // ------------------------------------------------------------------
        // Merged-geometry batcher: one mesh per material, no colliders.
        // ------------------------------------------------------------------

        private sealed class MeshBatch
        {
            private sealed class Data
            {
                public readonly List<Vector3> Vertices = new();
                public readonly List<Vector3> Normals = new();
                public readonly List<Vector2> Uvs = new();
                public readonly List<int> Triangles = new();
            }

            private readonly Dictionary<Material, Data> byMaterial = new();
            private InstancedPropCollector props;
            private HashSet<Material> instancedBoxes;
            private HashSet<Material> instancedCylinders;
            private HashSet<Material> instancedCones;

            /// <summary>Route boxes/cylinders/cones in the given prop
            /// materials through GPU instancing when the collector is
            /// active; everything else keeps merging as before.</summary>
            public void EnableInstancing(InstancedPropCollector collector,
                Material[] boxMaterials, Material[] cylinderMaterials,
                Material[] coneMaterials)
            {
                props = collector;
                instancedBoxes = new HashSet<Material>(boxMaterials);
                instancedCylinders = new HashSet<Material>(cylinderMaterials);
                instancedCones = new HashSet<Material>(coneMaterials);
            }

            private Data For(Material material)
            {
                if (!byMaterial.TryGetValue(material, out var data))
                {
                    data = new Data();
                    byMaterial[material] = data;
                }
                return data;
            }

            public void AddTri(Material material, Vector3 a, Vector3 b, Vector3 c, bool doubleSided = false)
            {
                var data = For(material);
                var normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-8f) return;
                normal.Normalize();
                var start = data.Vertices.Count;
                data.Vertices.Add(a);
                data.Vertices.Add(b);
                data.Vertices.Add(c);
                data.Normals.Add(normal);
                data.Normals.Add(normal);
                data.Normals.Add(normal);
                // World-planar UVs (dominant axis) so PBR road/water/
                // glass materials get real texture detail on merged
                // geometry; unmapped Lit materials ignore them.
                data.Uvs.Add(PlanarUv(a, normal));
                data.Uvs.Add(PlanarUv(b, normal));
                data.Uvs.Add(PlanarUv(c, normal));
                data.Triangles.Add(start);
                data.Triangles.Add(start + 1);
                data.Triangles.Add(start + 2);
                if (!doubleSided) return;
                var back = data.Vertices.Count;
                data.Vertices.Add(a);
                data.Vertices.Add(c);
                data.Vertices.Add(b);
                data.Normals.Add(-normal);
                data.Normals.Add(-normal);
                data.Normals.Add(-normal);
                data.Uvs.Add(PlanarUv(a, normal));
                data.Uvs.Add(PlanarUv(c, normal));
                data.Uvs.Add(PlanarUv(b, normal));
                data.Triangles.Add(back);
                data.Triangles.Add(back + 1);
                data.Triangles.Add(back + 2);
            }

            public void AddQuad(
                Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool flip = false)
            {
                if (flip)
                {
                    AddTri(material, a, c, b);
                    AddTri(material, a, d, c);
                }
                else
                {
                    AddTri(material, a, b, c);
                    AddTri(material, a, c, d);
                }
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

            public void AddBox(Material material, Vector3 centre, Vector3 size, Quaternion rotation)
            {
                if (props != null && instancedBoxes.Contains(material) &&
                    props.TryAddBox(material, centre, size, rotation))
                    return;
                var h = size * 0.5f;
                var corners = new Vector3[8];
                for (var i = 0; i < 8; i++)
                {
                    var local = new Vector3(
                        (i & 1) == 0 ? -h.x : h.x,
                        (i & 2) == 0 ? -h.y : h.y,
                        (i & 4) == 0 ? -h.z : h.z);
                    corners[i] = centre + rotation * local;
                }
                // Faces wound outward: -Z, +Z, -X, +X, -Y, +Y.
                AddQuad(material, corners[1], corners[0], corners[2], corners[3]);
                AddQuad(material, corners[4], corners[5], corners[7], corners[6]);
                AddQuad(material, corners[0], corners[4], corners[6], corners[2]);
                AddQuad(material, corners[5], corners[1], corners[3], corners[7]);
                AddQuad(material, corners[0], corners[1], corners[5], corners[4]);
                AddQuad(material, corners[2], corners[6], corners[7], corners[3]);
            }

            public void AddBeam(Material material, Vector3 from, Vector3 to, float thickness)
            {
                var direction = to - from;
                var length = direction.magnitude;
                if (length < 0.001f) return;
                direction /= length;
                var nearVertical = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f;
                var rotation = nearVertical
                    ? Quaternion.LookRotation(Vector3.forward, direction)
                    : Quaternion.LookRotation(direction);
                var size = nearVertical
                    ? new Vector3(thickness, length, thickness)
                    : new Vector3(thickness, thickness, length);
                AddBox(material, (from + to) * 0.5f, size, rotation);
            }

            public void AddCylinder(
                Material material, Vector3 from, Vector3 to, float radius, int sides)
            {
                if (props != null && instancedCylinders.Contains(material) &&
                    props.TryAddCylinder(material, from, to, radius))
                    return;
                var axis = to - from;
                if (axis.sqrMagnitude < 0.0001f) return;
                axis.Normalize();
                var helper = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f
                    ? Vector3.forward
                    : Vector3.up;
                var u = Vector3.Cross(helper, axis).normalized;
                var v = Vector3.Cross(axis, u).normalized;
                for (var s = 0; s < sides; s++)
                {
                    var a0 = s / (float)sides * Mathf.PI * 2f;
                    var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                    var o0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius;
                    var o1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
                    AddQuad(material, from + o0, from + o1, to + o1, to + o0);
                    AddTri(material, to, to + o0, to + o1);
                }
            }

            public void AddCone(
                Material material, Vector3 baseCentre, float radius, float height, int sides)
            {
                if (props != null && instancedCones.Contains(material) &&
                    props.TryAddCone(material, baseCentre, radius, height))
                    return;
                var apex = baseCentre + Vector3.up * height;
                for (var s = 0; s < sides; s++)
                {
                    var a0 = s / (float)sides * Mathf.PI * 2f;
                    var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                    var p0 = baseCentre + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                    var p1 = baseCentre + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                    AddTri(material, p1, p0, apex);
                }
            }

            public void AddDisc(
                Material material, Vector3 centre, float radius, Vector3 facing, int sides)
            {
                var normal = facing.normalized;
                var helper = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.9f
                    ? Vector3.forward
                    : Vector3.up;
                var u = Vector3.Cross(helper, normal).normalized;
                var v = Vector3.Cross(normal, u).normalized;
                for (var s = 0; s < sides; s++)
                {
                    var a0 = s / (float)sides * Mathf.PI * 2f;
                    var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                    var p0 = centre + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius;
                    var p1 = centre + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
                    AddTri(material, centre, p1, p0, true);
                }
            }

            public void Flush(Transform parent, string namePrefix)
            {
                var index = 0;
                foreach (var pair in byMaterial)
                {
                    var data = pair.Value;
                    if (data.Vertices.Count == 0) continue;
                    var mesh = new Mesh
                    {
                        name = $"{namePrefix} {index:00}",
                        indexFormat = data.Vertices.Count > 65000
                            ? IndexFormat.UInt32
                            : IndexFormat.UInt16
                    };
                    mesh.SetVertices(data.Vertices);
                    mesh.SetNormals(data.Normals);
                    mesh.SetUVs(0, data.Uvs);
                    mesh.RecalculateTangents();
                    mesh.SetTriangles(data.Triangles, 0);
                    mesh.RecalculateBounds();

                    var host = new GameObject($"{namePrefix} {index:00}");
                    host.transform.SetParent(parent, false);
                    host.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = host.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    // One merged mesh spans the stage; per-object shadow
                    // casting would redraw everything into the shadow map.
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = true;
                    index++;
                }
                byMaterial.Clear();
            }
        }
    }

    /// <summary>
    /// Night atmosphere for Downtown: deep blue-violet sky, warm sodium
    /// ambient bounce from the shopfronts, and exponential fog so the
    /// street ends melt into haze. CairoNightLightingPass rewrites
    /// fog/ambient/camera/moon every 0.5 s from its night hierarchy, so
    /// this component re-applies the stage values in LateUpdate (after
    /// that pass's Update), allocation-free. The coordinator may instead
    /// fold these values into CairoNightLightingPolicy per stage and drop
    /// this component; it only exists while this stage is built.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class DowntownNightAtmosphere : MonoBehaviour
    {
        private Camera mainCamera;
        private Light moon;
        private int lookupRetryFrames;

        private void LateUpdate()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (moon == null && --lookupRetryFrames <= 0)
            {
                // Throttled retry: no per-frame GameObject.Find churn if
                // the moon light is absent or renamed.
                lookupRetryFrames = 60;
                var moonObject = GameObject.Find("Moon Light");
                if (moonObject != null) moon = moonObject.GetComponent<Light>();
            }
            Apply(mainCamera, moon);
        }

        public static void Apply() => Apply(Camera.main, null);

        private static void Apply(Camera camera, Light directional)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.26f, 0.28f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.33f, 0.30f);
            RenderSettings.ambientGroundColor = new Color(0.13f, 0.12f, 0.16f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.16f, 0.15f, 0.30f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0032f;
            if (camera != null)
                camera.backgroundColor = new Color(0.10f, 0.11f, 0.26f);
            if (directional != null && directional.type == LightType.Directional)
            {
                // Cool moonlight raking across the rooftops; warmth comes
                // from the lamps/shopfronts, not the sky.
                directional.color = new Color(0.72f, 0.80f, 1f);
                directional.intensity = 1.15f;
                directional.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
            }
        }
    }
}
