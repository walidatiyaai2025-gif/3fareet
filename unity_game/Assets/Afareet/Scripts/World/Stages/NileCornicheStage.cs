using System;
using System.Collections.Generic;
using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.World.Stages
{
    /// <summary>
    /// Immutable description of the Nile Corniche stage, in the same spirit as
    /// the career/track config data in Afareet.Progression: a stable string id,
    /// a display name, and the numbers a stage-select / career node needs.
    /// Worker 5 registers this with the shared selection + career systems;
    /// nothing in this file edits shared bootstrap/career/HUD code.
    /// </summary>
    public readonly struct NileCornicheStageDefinition
    {
        public NileCornicheStageDefinition(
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
    /// Stage: كورنيش النيل (Nile Corniche), difficulty 2.
    ///
    /// A full-3D authored procedural dusk circuit. The eastern straight is the
    /// corniche itself: promenade, stone railing, palm rows and lamps with the
    /// river (emissive reflection streaks, feluccas, an island, a far-bank
    /// skyline) on the driver's right. Two arch bridges cross over the road
    /// and out over the water at the north and south ends. The western return
    /// runs between lit-window buildings with two chicanes; the north end is a
    /// hairpin, the south end a fast sweeper back onto the corniche.
    ///
    /// Integration contract (existing public APIs only):
    ///  - <see cref="Build"/> returns the same <see cref="TrackRuntime"/> shape
    ///    as CairoTrackBuilder.Build, with waypoints named "Waypoint NN" so the
    ///    self-installing traffic/spectacle passes find the route, and a 14 m
    ///    road so RaceDirector's boundary half-width (7 m), ordered checkpoint
    ///    triggers and AiRacer.Configure(waypoints, index) work unchanged.
    ///  - Visual checkpoint gates stand on every 6th waypoint; the ordered
    ///    race checkpoints themselves are built by RaceDirector as usual.
    ///  - Ambient traffic comes from CairoTrafficPass reusing those
    ///    waypoints. Q1 conflict for the coordinator: that pass parks cars
    ///    at lateral 9.32 m, which is now inside the Q1 guardrail face
    ///    (9.5 m); parked cars must move behind the rail or be suppressed
    ///    on this stage (traffic files are outside this slice).
    ///  - Q1 corridor (NFS §2): 14 m drivable asphalt, 2.5 m
    ///    non-collidable shoulder/rumble each side, then a continuous
    ///    dark-metal guardrail both sides (river side included, no gap)
    ///    whose inner face is at |lateral| 9.5 m with a collider exactly
    ///    matching the visible panel. Every prop stands behind that face;
    ///    the decorative river railing at 12.3 m is scenery behind it.
    ///  - Practical lights: 6 vertex-rendered point lights, inside the
    ///    CairoNightLightingPolicy budget (Low tier caps enabled practicals
    ///    at 8); the lighting pass re-budgets them every refresh.
    ///
    /// Registration lines for the coordinator (Worker 5), e.g. in bootstrap:
    ///   var track = stageId == NileCornicheStage.StageId
    ///       ? NileCornicheStage.Build(transform)
    ///       : CairoTrackBuilder.Build(transform);
    /// and a career node with trackId: NileCornicheStage.StageId,
    /// title from NileCornicheStage.Definition.ArabicName.
    ///
    /// All geometry is original and procedural. Static scenery is merged into
    /// one mesh per material (56 materials, so ~56 draw calls for all
    /// static scenery, shadow-casting off); the only
    /// per-frame work is felucca bobbing and the dusk atmosphere re-apply,
    /// both allocation-free.
    /// </summary>
    public static class NileCornicheStage
    {
        public const string StageId = "nile_corniche";
        public const string ArabicName = "كورنيش النيل";
        public const string EnglishName = "Nile Corniche";
        public const int Difficulty = 2;
        public const int RivalCount = 3;
        public const float RoadWidth = 14f;
        // Q1 track-surface standard (NFS §2): drivable half-width 7 m,
        // 2.5 m non-collidable shoulder, guardrail inner face at 9.5 m.
        public const float ShoulderWidth = 2.5f;
        public const float GuardrailInnerLateral =
            RoadWidth * .5f + ShoulderWidth; // 9.5
        public const float GuardrailThickness = .35f;
        public const float GuardrailOuterLateral =
            GuardrailInnerLateral + GuardrailThickness; // 9.85
        public const float GuardrailHeight = 1.05f; // panel + top rail
        // Road collision slab extends under both shoulders to the rail's
        // outer face (Ring Road pattern) so the shoulder is supported
        // right up to the rail, sagitta included; top flush at 0.20 m.
        public const float RoadCollisionWidth = GuardrailOuterLateral * 2f;
        // Prop laterals: full visible extent behind the rail outer face.
        public const float GatePylonLateral = 10.85f; // base inner 10.28
        public const float StartTowerLateral = 10.85f; // gold cap inner 10.40
        public const float LampLateral = 11.0f; // base inner 10.70
        public const float PalmLateral = 11.2f; // trunk inner ~10.96
        public const float PalmPromenadeLateral = 11.55f;
        public const float ChevronLateral = 11.7f; // board inner edge 10.60
        // Lowest overhead furniture over the corridor (clear of car and
        // chase camera): bridge deck underside, gate chevrons, banner.
        public const float BridgeDeckBottomHeight = 9.05f;
        public const float GateChevronBottomHeight = 4.99f;
        public const float StartBannerBottomHeight = 5.52f;
        public const int SamplesPerControlPoint = 3;
        public const int CheckpointGateEvery = 6;
        public const int PracticalLightCount = 6;

        private const float RoadSurfaceY = 0.20f;
        private const float SidewalkY = 0.26f;
        private const float WaterY = -1.2f;
        private const float RiverbankX = 53.5f;

        // Authored loop, counter-clockwise seen from above with +X east
        // (river side) and +Z north. Start/finish sits on the corniche
        // straight heading north, river on the right.
        private static readonly Vector3[] ControlPointData =
        {
            new(39.5f, 0f, -62.4f),   // 00 start/finish, corniche straight
            new(41.6f, 0f, -33.3f),   // 01 corniche gentle right
            new(38.5f, 0f, -4.2f),    // 02 corniche gentle left (S-curve)
            new(41.6f, 0f, 25.0f),    // 03 corniche gentle right
            new(38.5f, 0f, 49.9f),    // 04 corniche gentle left
            new(40.6f, 0f, 70.7f),    // 05 under the north bridge approach
            new(35.4f, 0f, 89.4f),    // 06 north-east curve
            new(26.0f, 0f, 101.9f),   // 07 hairpin entry
            new(11.4f, 0f, 109.2f),   // 08 hairpin
            new(-4.2f, 0f, 110.2f),   // 09 hairpin apex, heading west
            new(-18.7f, 0f, 103.0f),  // 10 hairpin exit
            new(-29.1f, 0f, 89.4f),   // 11 west return entry
            new(-34.3f, 0f, 65.5f),   // 12 west straight, heading south
            new(-28.1f, 0f, 40.6f),   // 13 chicane right
            new(-35.4f, 0f, 15.6f),   // 14 chicane left
            new(-29.1f, 0f, -9.4f),   // 15 chicane right
            new(-35.4f, 0f, -34.3f),  // 16 chicane left
            new(-30.2f, 0f, -59.3f),  // 17 west straight exit
            new(-20.8f, 0f, -78.0f),  // 18 south-west sweeper
            new(-5.2f, 0f, -91.5f),   // 19 south sweeper
            new(11.4f, 0f, -97.8f),   // 20 south straight, heading east
            new(26.0f, 0f, -95.7f),   // 21 under the south bridge
            new(35.4f, 0f, -87.4f),   // 22 final curve onto the corniche
            new(38.5f, 0f, -74.9f)    // 23 start approach
        };

        public static int WaypointCount => ControlPointData.Length * SamplesPerControlPoint;

        public static NileCornicheStageDefinition Definition => new(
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
        /// control point = 72 ordered route points, matching the existing
        /// Cairo track's segment count so checkpoint/AI/traffic cadences and
        /// route length (~500 m) stay comparable.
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

        public static float RouteLengthMeters()
        {
            var route = SampleRoute();
            var length = 0f;
            for (var i = 0; i < route.Length; i++)
                length += Vector3.Distance(route[i], route[(i + 1) % route.Length]);
            return length;
        }

        /// <summary>
        /// Waypoint indices carrying a visual checkpoint gate, in race order.
        /// Index 0 is the start/finish gantry. The ordered race checkpoints
        /// themselves remain RaceDirector's per-waypoint triggers.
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
            var root = new GameObject("NILE CORNICHE // كورنيش النيل").transform;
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
                new[] { palette.LampGlow, palette.WindowWarm, palette.WindowDim, palette.WindowCyan, palette.ShopGlow, palette.DateFruit, palette.RailingIron },
                new[] { palette.PalmTrunk, palette.PalmTrunkDark, palette.LampIron },
                new[] { palette.LampIron });

            BuildGroundAndRiver(batch, palette);
            BuildRoad(batch, palette, route, frames);
            BuildPromenadeAndRailing(batch, palette, route, frames);
            BuildGuardrailsAndChevrons(batch, palette, route, frames, root);
            BuildPalmsAndLamps(batch, palette, route, frames);
            BuildBuildings(batch, palette, route, frames);
            BuildBridges(batch, palette);
            BuildFarBankAndIsland(batch, palette);
            BuildGatesAndGantry(batch, palette, route, frames, root);
            batch.Flush(root, "Nile Corniche Merged");
            props.Flush();

            BuildWaypointsAndCollision(root, track, route, frames);
            BuildFeluccas(root, palette);
            BuildPracticalLights(root, route, frames);

            root.gameObject.AddComponent<NileDuskAtmosphere>();
            NileDuskAtmosphere.Apply();

            Debug.Log(
                $"AFAREET_STAGE_NILE_CORNICHE_ACTIVE id={StageId} difficulty={Difficulty} " +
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

        // ------------------------------------------------------------------
        // Ground, river, sky
        // ------------------------------------------------------------------

        private static void BuildGroundAndRiver(MeshBatch batch, Palette p)
        {
            // City ground west of the riverbank.
            batch.AddQuad(p.CityGround,
                new Vector3(-190f, 0f, -190f), new Vector3(RiverbankX, 0f, -190f),
                new Vector3(RiverbankX, 0f, 190f), new Vector3(-190f, 0f, 190f), flip: true);
            // Inner-loop park lawn, slightly raised so the infield reads green
            // against the asphalt instead of as more city ground.
            batch.AddQuad(p.ParkGreen,
                new Vector3(-24f, 0.06f, -72f), new Vector3(28f, 0.06f, -72f),
                new Vector3(28f, 0.06f, 84f), new Vector3(-24f, 0.06f, 84f), flip: true);
            // Quay embankment sloping down to the water.
            batch.AddQuad(p.QuayStone,
                new Vector3(RiverbankX, SidewalkY, -190f), new Vector3(58.5f, WaterY, -190f),
                new Vector3(58.5f, WaterY, 190f), new Vector3(RiverbankX, SidewalkY, 190f), flip: true);
            // The river itself.
            batch.AddQuad(p.Water,
                new Vector3(58.5f, WaterY, -280f), new Vector3(300f, WaterY, -280f),
                new Vector3(300f, WaterY, 280f), new Vector3(58.5f, WaterY, 280f), flip: true);

            // Emissive reflection streaks: elongated quads lying on the water,
            // denser and longer near the corniche lamps and under the bridges.
            for (var i = 0; i < 150; i++)
            {
                var seed = 7000 + i * 17;
                var nearBank = i < 90;
                var x = nearBank ? 60f + Hash(seed) * 55f : 115f + Hash(seed) * 95f;
                var z = -170f + Hash(seed + 1) * 340f;
                var length = 3.5f + Hash(seed + 2) * 9f;
                var width = 0.16f + Hash(seed + 3) * 0.30f;
                var mat = i % 5 == 0 ? p.StreakCyan : i % 7 == 0 ? p.StreakMagenta : p.StreakGold;
                var y = WaterY + 0.06f;
                batch.AddQuad(mat,
                    new Vector3(x, y, z - width), new Vector3(x + length, y, z - width * 0.4f),
                    new Vector3(x + length, y, z + width * 0.4f), new Vector3(x, y, z + width),
                    flip: true);
            }

            // Dusk horizon backdrop east over the river: stacked emissive
            // bands (deep violet up top, burnt orange at the waterline) and a
            // low sun disc. Fog softens the seam at this distance.
            batch.AddQuad(p.SkyBandHigh,
                new Vector3(295f, 34f, -300f), new Vector3(295f, 34f, 300f),
                new Vector3(295f, 120f, 300f), new Vector3(295f, 120f, -300f));
            batch.AddQuad(p.SkyBandMid,
                new Vector3(295f, 13f, -300f), new Vector3(295f, 13f, 300f),
                new Vector3(295f, 34f, 300f), new Vector3(295f, 34f, -300f));
            batch.AddQuad(p.SkyBandLow,
                new Vector3(295f, -2f, -300f), new Vector3(295f, -2f, 300f),
                new Vector3(295f, 13f, 300f), new Vector3(295f, 13f, -300f));
            batch.AddDisc(p.SunDisc, new Vector3(292f, 15f, -34f), 11f, Vector3.left, 24);
            batch.AddDisc(p.MoonDisc, new Vector3(292f, 62f, 150f), 4.5f, Vector3.left, 20);
        }

        // ------------------------------------------------------------------
        // Road ribbon, markings, gutters
        // ------------------------------------------------------------------

        private static void BuildRoad(MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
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
                // Dark gutter channels just inside each edge line.
                Strip(batch, p.Gutter, a, ra, b, rb, half - 0.55f, half, RoadSurfaceY + 0.012f);
                Strip(batch, p.Gutter, a, ra, b, rb, -half, -half + 0.55f, RoadSurfaceY + 0.012f);
                // Solid edge lines.
                Strip(batch, p.EdgeLine, a, ra, b, rb, half - 0.85f, half - 0.62f, RoadSurfaceY + 0.02f);
                Strip(batch, p.EdgeLine, a, ra, b, rb, -half + 0.62f, -half + 0.85f, RoadSurfaceY + 0.02f);
                // Q1 shoulder: flush non-collidable stone/rumble strip
                // from the asphalt edge (7 m) under the guardrail to its
                // outer face (9.85 m), with a continuous neon strip just
                // inside the rail face so the corridor reads at speed.
                Strip(batch, p.Promenade, a, ra, b, rb,
                    half, GuardrailOuterLateral, RoadSurfaceY + 0.006f);
                Strip(batch, p.Promenade, a, ra, b, rb,
                    -GuardrailOuterLateral, -half, RoadSurfaceY + 0.006f);
                Strip(batch, p.ArchGlow, a, ra, b, rb,
                    GuardrailInnerLateral - 0.38f, GuardrailInnerLateral - 0.18f,
                    RoadSurfaceY + 0.018f);
                Strip(batch, p.ArchGlow, a, ra, b, rb,
                    -GuardrailInnerLateral + 0.18f, -GuardrailInnerLateral + 0.38f,
                    RoadSurfaceY + 0.018f);
                // Rumble ribs across the shoulder (visual only).
                if (i % 2 == 0)
                {
                    var midRight = (ra + rb).normalized;
                    foreach (var side in new[] { -1f, 1f })
                    {
                        var rib = (a + b) * 0.5f +
                                  midRight * (side * (half + ShoulderWidth * 0.5f));
                        rib.y = RoadSurfaceY + 0.015f;
                        batch.AddBox(p.DrainDark, rib,
                            new Vector3(ShoulderWidth - 0.4f, 0.03f, 0.35f),
                            Quaternion.LookRotation(frames[i].Tangent));
                    }
                }
                // Sidewalks behind the guardrail, both sides.
                Strip(batch, p.Sidewalk, a, ra, b, rb,
                    GuardrailOuterLateral, GuardrailOuterLateral + 2.55f, SidewalkY);
                Strip(batch, p.Sidewalk, a, ra, b, rb,
                    -GuardrailOuterLateral - 2.55f, -GuardrailOuterLateral, SidewalkY);
                // Curb faces between shoulder and sidewalk, behind the rail.
                batch.AddQuad(p.Curb,
                    At(a, ra, GuardrailOuterLateral, RoadSurfaceY),
                    At(a, ra, GuardrailOuterLateral, SidewalkY),
                    At(b, rb, GuardrailOuterLateral, SidewalkY),
                    At(b, rb, GuardrailOuterLateral, RoadSurfaceY));
                batch.AddQuad(p.Curb,
                    At(a, ra, -GuardrailOuterLateral, SidewalkY),
                    At(a, ra, -GuardrailOuterLateral, RoadSurfaceY),
                    At(b, rb, -GuardrailOuterLateral, RoadSurfaceY),
                    At(b, rb, -GuardrailOuterLateral, SidewalkY));

                // Dashed centre + lane lines on the middle of each segment.
                Dash(batch, p.CentreLine, a, ra, b, rb, 0f, 0.20f);
                Dash(batch, p.LaneLine, a, ra, b, rb, 3.5f, 0.15f);
                Dash(batch, p.LaneLine, a, ra, b, rb, -3.5f, 0.15f);

                // Drain grates in the gutter, alternating sides.
                if (i % 4 == 0)
                {
                    var side = i % 8 == 0 ? 1f : -1f;
                    var centre = (a + b) * 0.5f + (ra + rb) * 0.5f * side * (half - 0.28f);
                    centre.y = RoadSurfaceY + 0.03f;
                    var rot = Quaternion.LookRotation(frames[i].Tangent);
                    batch.AddBox(p.DrainDark, centre, new Vector3(0.5f, 0.03f, 0.9f), rot);
                }
            }

            // Zebra crossings where the bridge stairs meet the corniche.
            Crosswalk(batch, p, route, frames, 17);
            Crosswalk(batch, p, route, frames, 63);
        }

        private static Vector3 At(Vector3 point, Vector3 right, float lateral, float y)
        {
            var v = point + right * lateral;
            v.y = y;
            return v;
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
            var point = route[index];
            var right = frames[index].Right;
            var tangent = frames[index].Tangent;
            for (var s = -3; s <= 3; s++)
            {
                var centre = point + right * (s * 1.8f);
                centre.y = RoadSurfaceY + 0.03f;
                batch.AddBox(p.EdgeLine, centre, new Vector3(0.9f, 0.03f, 3.2f),
                    Quaternion.LookRotation(tangent));
            }
        }

        // ------------------------------------------------------------------
        // Promenade, railing, palms, lamps
        // ------------------------------------------------------------------

        private static bool IsCornicheSegment(Vector3 a, Vector3 b) => a.x > 26f && b.x > 26f;

        private static void BuildPromenadeAndRailing(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                if (!IsCornicheSegment(route[i], route[j])) continue;
                var a = route[i];
                var b = route[j];
                var ra = frames[i].Right;
                var rb = frames[j].Right;

                // Wide stone promenade between sidewalk and river railing.
                Strip(batch, p.Promenade, a, ra, b, rb, 10.4f, 12.7f, SidewalkY + 0.02f);
                // Decorative darker inlay band down the promenade centre.
                Strip(batch, p.PromenadeInlay, a, ra, b, rb, 11.35f, 11.75f, SidewalkY + 0.035f);

                // Railing: stone plinth, two iron rails, a post per waypoint.
                var railA = At(a, ra, 12.3f, 0f);
                var railB = At(b, rb, 12.3f, 0f);
                batch.AddBeam(p.QuayStone,
                    railA + Vector3.up * (SidewalkY + 0.14f),
                    railB + Vector3.up * (SidewalkY + 0.14f), 0.34f);
                batch.AddBeam(p.RailingIron,
                    railA + Vector3.up * (SidewalkY + 0.62f),
                    railB + Vector3.up * (SidewalkY + 0.62f), 0.07f);
                batch.AddBeam(p.RailingIron,
                    railA + Vector3.up * (SidewalkY + 1.08f),
                    railB + Vector3.up * (SidewalkY + 1.08f), 0.09f);
                batch.AddBox(p.RailingIron,
                    railA + Vector3.up * (SidewalkY + 0.55f),
                    new Vector3(0.14f, 1.1f, 0.14f), Quaternion.identity);
                batch.AddBox(p.LampGlow,
                    railA + Vector3.up * (SidewalkY + 1.18f),
                    new Vector3(0.17f, 0.17f, 0.17f), Quaternion.identity);
            }
        }

        /// <summary>
        /// Q1 continuous guardrail, both sides, every segment (river side
        /// included: no gap to fall through to the promenade/water). The
        /// collider box and the visible panel share centre, thickness,
        /// height and length, so the collidable face is exactly the
        /// visible face. Sagitta-safe (Giza pattern plus a joint term):
        /// the chord is pushed outward so the face sits at 9.5 m
        /// mid-segment on straights and never dips inside 9.5 m at
        /// joints (a few cm proud at the hairpin), and each run overlaps
        /// its neighbour by 0.2 m so the line has no gap. Corner
        /// chevron boards stand behind the rail on the outside of real
        /// corners (visual only, board inner edge at 10.6 m).
        /// </summary>
        private static void BuildGuardrailsAndChevrons(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames, Transform root)
        {
            const float panelHeight = 0.78f;
            const float overlap = 0.2f;
            for (var i = 0; i < route.Length; i++)
            {
                var j = (i + 1) % route.Length;
                var prev = (i - 1 + route.Length) % route.Length;
                var dirIn = (route[i] - route[prev]).normalized;
                var dirSeg = (route[j] - route[i]).normalized;
                var dirOut = (route[(j + 1) % route.Length] - route[j]).normalized;
                var turn = Mathf.Max(
                    Vector3.Angle(dirIn, dirSeg), Vector3.Angle(dirSeg, dirOut))
                    * Mathf.Deg2Rad;
                var jointPush = GuardrailInnerLateral *
                                (1f / Mathf.Cos(turn * 0.5f) - 1f) +
                                overlap * 0.5f * Mathf.Sin(turn * 0.5f);

                for (var side = -1; side <= 1; side += 2)
                {
                    var sideDir = (frames[i].Right + frames[j].Right).normalized * side;
                    var centreOffset = GuardrailInnerLateral + GuardrailThickness * 0.5f;
                    var a = route[i] + frames[i].Right * (side * centreOffset);
                    var b = route[j] + frames[j].Right * (side * centreOffset);
                    var routeMid = (route[i] + route[j]) * 0.5f;
                    var chordMid = (a + b) * 0.5f;
                    var push = centreOffset -
                               Vector3.Dot(chordMid - routeMid, sideDir) + jointPush;
                    if (push > 0f)
                    {
                        a += sideDir * push;
                        b += sideDir * push;
                    }
                    var mid = (a + b) * 0.5f;
                    var length = Vector3.Distance(a, b) + overlap;
                    var rotation = Quaternion.LookRotation((b - a).normalized);

                    // Dark-metal panel + steel top rail (same thickness),
                    // neon strip flush with the inner face.
                    batch.AddBox(p.RailingIron, mid + Vector3.up * (panelHeight * 0.5f),
                        new Vector3(GuardrailThickness, panelHeight, length), rotation);
                    batch.AddBox(p.BridgeSteel,
                        mid + Vector3.up * (panelHeight +
                            (GuardrailHeight - panelHeight) * 0.5f),
                        new Vector3(GuardrailThickness,
                            GuardrailHeight - panelHeight, length), rotation);
                    batch.AddBox(p.ArchGlow,
                        mid - sideDir * (GuardrailThickness * 0.5f - 0.02f) +
                        Vector3.up * 0.62f,
                        new Vector3(0.04f, 0.14f, length), rotation);
                    // Support posts behind the panel, never in the corridor.
                    if (i % 2 == 0)
                        batch.AddBox(p.RailingIron,
                            route[i] + frames[i].Right *
                                (side * (GuardrailInnerLateral + 0.55f)) +
                            Vector3.up * (GuardrailHeight * 0.5f),
                            new Vector3(0.16f, GuardrailHeight, 0.16f),
                            Quaternion.LookRotation(frames[i].Tangent));

                    var collision = new GameObject("Nile Guardrail Collision");
                    collision.transform.SetParent(root, false);
                    collision.transform.SetPositionAndRotation(
                        mid + Vector3.up * (GuardrailHeight * 0.5f), rotation);
                    collision.AddComponent<BoxCollider>().size =
                        new Vector3(GuardrailThickness, GuardrailHeight, length);
                }

                // Chevron board on the outside of real corners, facing
                // oncoming traffic, behind the guardrail.
                var curvature = 1f - Vector3.Dot(frames[i].Tangent, frames[j].Tangent);
                if (i % 4 != 0 || curvature <= 0.006f) continue;
                var turnSign = Vector3.Cross(frames[i].Tangent, frames[j].Tangent).y;
                var outside = turnSign >= 0f ? -1f : 1f;
                var boardCentre = route[i] +
                                  frames[i].Right * (outside * ChevronLateral);
                var facing = Quaternion.LookRotation(-frames[i].Tangent);
                batch.AddBox(p.GatePylon, boardCentre + Vector3.up * 1.7f,
                    new Vector3(2.2f, 0.95f, 0.14f), facing);
                foreach (var post in new[] { -0.8f, 0.8f })
                    batch.AddBox(p.LampIron,
                        route[i] + frames[i].Right *
                            (outside * ChevronLateral + post) + Vector3.up * 0.85f,
                        new Vector3(0.16f, 1.7f, 0.16f), facing);
                foreach (var stripe in new[] { -0.45f, 0.45f })
                    batch.AddBox(p.GateGold,
                        boardCentre + frames[i].Right * stripe -
                        frames[i].Tangent * 0.11f + Vector3.up * 1.7f,
                        new Vector3(0.28f, 0.8f, 0.06f),
                        facing * Quaternion.Euler(0f, 0f, stripe < 0f ? 38f : -38f));
            }
        }

        private static void BuildPalmsAndLamps(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            for (var i = 0; i < route.Length; i++)
            {
                var point = route[i];
                var right = frames[i].Right;
                var corniche = point.x > 26f;

                // Palm row on the promenade, river side.
                if (corniche && i % 2 == 0)
                    Palm(batch, p, At(point, right, PalmPromenadeLateral, SidewalkY), 500 + i, 1f);
                // Second, sparser palm row on the city side of the corniche.
                if (corniche && i % 4 == 2)
                    Palm(batch, p, At(point, right, -PalmLateral, SidewalkY), 900 + i, 0.9f);
                // Occasional palms on the west return and hairpin infield edge.
                if (!corniche && i % 6 == 3)
                    Palm(batch, p, At(point, right, PalmLateral, SidewalkY), 1300 + i, 0.95f);
                if (!corniche && i % 8 == 5)
                    Palm(batch, p, At(point, right, -PalmLateral, SidewalkY), 1700 + i, 0.85f);

                // Ornate corniche lamps alternating sides; emissive lanterns
                // everywhere, real point lights only at the budgeted few.
                if (i % 4 == 0)
                {
                    var side = i % 8 == 0 ? 1f : -1f;
                    if (corniche && side < 0f) side = 1f;
                    Lamp(batch, p, At(point, right, side * LampLateral, SidewalkY), frames[i].Tangent, side);
                }
            }
        }

        private static void Palm(MeshBatch batch, Palette p, Vector3 basePoint, int seed, float scale)
        {
            var lean = (Hash(seed) - 0.5f) * 0.22f;
            var leanDir = new Vector3(lean, 1f, (Hash(seed + 1) - 0.5f) * 0.22f).normalized;
            var height = (5.6f + Hash(seed + 2) * 1.8f) * scale;
            var crown = basePoint + leanDir * height;

            // Segmented, slightly leaning trunk with ring bulges.
            var segments = 4;
            for (var s = 0; s < segments; s++)
            {
                var from = basePoint + leanDir * (height * s / segments);
                var to = basePoint + leanDir * (height * (s + 1) / segments);
                var radius = Mathf.Lerp(0.24f, 0.13f, s / (float)segments) * scale;
                batch.AddCylinder(p.PalmTrunk, from, to, radius, 7);
                batch.AddCylinder(p.PalmTrunkDark, to - leanDir * 0.09f, to + leanDir * 0.09f,
                    radius * 1.18f, 7);
            }

            // Date clusters under the crown.
            for (var d = 0; d < 3; d++)
            {
                var angle = d * 2.1f + Hash(seed + 3) * 6.28f;
                var pos = crown + new Vector3(Mathf.Cos(angle) * 0.35f, -0.45f, Mathf.Sin(angle) * 0.35f);
                batch.AddBox(p.DateFruit, pos, new Vector3(0.34f, 0.55f, 0.34f),
                    Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
            }

            // Fronds: tapered double-sided triangles arcing out and down,
            // two tiers so the crown reads full from the chase camera.
            for (var tier = 0; tier < 2; tier++)
            {
                var fronds = tier == 0 ? 8 : 6;
                var lift = tier == 0 ? 0.55f : 0.05f;
                var length = (tier == 0 ? 2.7f : 3.3f) * scale;
                for (var f = 0; f < fronds; f++)
                {
                    var angle = (f + tier * 0.5f) / fronds * Mathf.PI * 2f + Hash(seed + 4) * 0.6f;
                    var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var side = new Vector3(-dir.z, 0f, dir.x);
                    var mid = crown + dir * (length * 0.55f) + Vector3.up * lift;
                    var tip = crown + dir * length + Vector3.up * (lift - 1.15f);
                    var mat = (f + tier) % 3 == 0 ? p.PalmFrondLight : p.PalmFrond;
                    batch.AddTri(mat, crown + side * 0.16f, crown - side * 0.16f, mid, true);
                    batch.AddTri(mat, mid + side * 0.30f, mid - side * 0.30f, tip, true);
                }
            }
        }

        private static void Lamp(
            MeshBatch batch, Palette p, Vector3 basePoint, Vector3 tangent, float side)
        {
            var top = basePoint + Vector3.up * 5.4f;
            batch.AddCylinder(p.LampIron, basePoint, basePoint + Vector3.up * 0.5f, 0.30f, 8);
            batch.AddCylinder(p.LampIron, basePoint + Vector3.up * 0.4f, top, 0.09f, 7);
            batch.AddCylinder(p.LampIron, basePoint + Vector3.up * 2.6f,
                basePoint + Vector3.up * 2.85f, 0.16f, 7);
            // Twin lanterns on a crossarm over the road/promenade.
            var armDir = Vector3.Cross(Vector3.up, tangent).normalized * -side;
            foreach (var dirSign in new[] { 1f, -1f })
            {
                var lantern = top + armDir * (0.85f * dirSign) + Vector3.up * 0.25f;
                batch.AddBeam(p.LampIron, top + Vector3.up * 0.55f, lantern + Vector3.up * 0.35f, 0.07f);
                batch.AddBox(p.LampGlow, lantern, new Vector3(0.34f, 0.46f, 0.34f), Quaternion.identity);
                batch.AddCone(p.LampIron, lantern + Vector3.up * 0.23f, 0.34f, 0.34f, 6);
            }
            batch.AddBox(p.LampGlow, top + Vector3.up * 0.85f,
                new Vector3(0.22f, 0.30f, 0.22f), Quaternion.identity);
        }

        // ------------------------------------------------------------------
        // Buildings with lit windows (land side)
        // ------------------------------------------------------------------

        private static void BuildBuildings(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames)
        {
            for (var i = 0; i < route.Length; i += 3)
            {
                var point = route[i];
                var right = frames[i].Right;
                var corniche = point.x > 26f;
                // Buildings never on the river side of the corniche.
                var sides = corniche ? new[] { -1f } : new[] { 1f, -1f };
                foreach (var side in sides)
                {
                    var seed = 3000 + i * 31 + (side > 0f ? 7 : 13);
                    if (Hash(seed) < 0.16f) continue; // occasional gap / side street
                    // Q1: centre >= 19 m out so the facade (>= 11.7 m),
                    // balcony and awning front (>= 10.0 m, overhead)
                    // all stay behind the guardrail face; at the old
                    // 16.5 m offset the awning reached 7.6 m.
                    var offset = 19f + Hash(seed + 1) * 4f;
                    var centre = At(point, right, side * offset, 0f);
                    // Keep clear of every other part of the route (hairpin and
                    // sweeper infields) and of the riverbank.
                    if (centre.x > RiverbankX - 9f) continue;
                    if (MinRouteDistance(centre, route) < 14.5f) continue;
                    Building(batch, p, centre, right * side, seed);
                }
            }
        }

        private static void Building(
            MeshBatch batch, Palette p, Vector3 centre, Vector3 outward, int seed)
        {
            var width = 9f + Hash(seed + 2) * 5f;
            var depth = 9f + Hash(seed + 3) * 4f;
            var height = 11f + Hash(seed + 4) * 19f;
            var facing = -outward; // facade looks back at the road
            var rotation = Quaternion.LookRotation(facing);
            var facade = p.Facades[Mathf.FloorToInt(Hash(seed + 5) * p.Facades.Length) % p.Facades.Length];

            batch.AddBox(facade, centre + Vector3.up * (height * 0.5f),
                new Vector3(width, height, depth), rotation);
            // Cornice + parapet + roof clutter (water tank, AC boxes).
            batch.AddBox(p.RoofTrim, centre + Vector3.up * (height + 0.22f),
                new Vector3(width + 0.5f, 0.45f, depth + 0.5f), rotation);
            var tankLocal = new Vector3((Hash(seed + 6) - 0.5f) * width * 0.5f, 0f,
                (Hash(seed + 7) - 0.5f) * depth * 0.5f);
            var tankPos = centre + rotation * tankLocal + Vector3.up * height;
            batch.AddCylinder(p.RoofTank, tankPos + Vector3.up * 0.45f,
                tankPos + Vector3.up * 2.1f, 0.95f, 9);
            batch.AddCone(p.RoofTank, tankPos + Vector3.up * 2.1f, 1.05f, 0.7f, 9);
            for (var a = 0; a < 3; a++)
            {
                var local = new Vector3((Hash(seed + 8 + a) - 0.5f) * width * 0.7f, 0f,
                    (Hash(seed + 11 + a) - 0.5f) * depth * 0.7f);
                batch.AddBox(p.RoofTrim,
                    centre + rotation * local + Vector3.up * (height + 0.55f),
                    new Vector3(1.1f, 0.8f, 0.8f), rotation);
            }
            // Balcony slabs on some facades.
            if (Hash(seed + 14) > 0.45f)
            {
                for (var floor = 1; floor * 3.1f < height - 1.5f; floor++)
                {
                    var local = new Vector3(0f, floor * 3.1f - 0.9f, depth * 0.5f + 0.55f);
                    batch.AddBox(p.RoofTrim, centre + rotation * local,
                        new Vector3(width * 0.72f, 0.18f, 1.1f), rotation);
                }
            }

            // Lit windows on the road-facing facade.
            var cols = Mathf.Max(2, Mathf.FloorToInt(width / 2.3f));
            var rows = Mathf.Max(2, Mathf.FloorToInt((height - 3.4f) / 3.1f));
            for (var row = 0; row < rows; row++)
            {
                for (var col = 0; col < cols; col++)
                {
                    var wseed = seed * 131 + row * 17 + col * 7;
                    var lit = Hash(wseed);
                    if (lit < 0.38f) continue;
                    var local = new Vector3(
                        (col - (cols - 1) * 0.5f) * 2.3f,
                        3.6f + row * 3.1f,
                        depth * 0.5f + 0.06f);
                    var mat = lit > 0.92f ? p.WindowCyan : lit > 0.72f ? p.WindowWarm : p.WindowDim;
                    batch.AddBox(mat, centre + rotation * local,
                        new Vector3(1.05f, 1.45f, 0.10f), rotation);
                }
            }

            // Ground-floor shopfront glow + awning on the street side.
            if (Hash(seed + 15) > 0.35f)
            {
                var shopLocal = new Vector3(0f, 1.55f, depth * 0.5f + 0.10f);
                batch.AddBox(p.ShopGlow, centre + rotation * shopLocal,
                    new Vector3(width * 0.78f, 2.5f, 0.16f), rotation);
                var awningLocal = new Vector3(0f, 3.05f, depth * 0.5f + 0.85f);
                batch.AddBox(p.Awning, centre + rotation * awningLocal,
                    new Vector3(width * 0.84f, 0.12f, 1.8f),
                    rotation * Quaternion.Euler(-16f, 0f, 0f));
            }
        }

        // ------------------------------------------------------------------
        // Arch bridges over the corniche and the river
        // ------------------------------------------------------------------

        private static void BuildBridges(MeshBatch batch, Palette p)
        {
            Bridge(batch, p, 88f, 4100);
            Bridge(batch, p, -84f, 5200);
        }

        private static void Bridge(MeshBatch batch, Palette p, float z, int seed)
        {
            const float deckY = 9.5f;
            const float deckFromX = 14f;
            const float deckToX = 214f;
            var deckCentre = new Vector3((deckFromX + deckToX) * 0.5f, deckY, z);

            // Deck slab, road surface, edge girders and railings.
            batch.AddBox(p.BridgeSteel, deckCentre,
                new Vector3(deckToX - deckFromX, 0.9f, 10.5f), Quaternion.identity);
            batch.AddBox(p.Asphalt, deckCentre + Vector3.up * 0.52f,
                new Vector3(deckToX - deckFromX, 0.14f, 8.6f), Quaternion.identity);
            foreach (var side in new[] { -1f, 1f })
            {
                batch.AddBox(p.BridgeAccent, deckCentre + new Vector3(0f, 0.1f, side * 5.35f),
                    new Vector3(deckToX - deckFromX, 1.15f, 0.35f), Quaternion.identity);
                batch.AddBeam(p.RailingIron,
                    new Vector3(deckFromX, deckY + 1.65f, z + side * 5.1f),
                    new Vector3(deckToX, deckY + 1.65f, z + side * 5.1f), 0.09f);
                for (var x = deckFromX + 4f; x < deckToX; x += 8f)
                    batch.AddBox(p.RailingIron, new Vector3(x, deckY + 1.05f, z + side * 5.1f),
                        new Vector3(0.12f, 1.2f, 0.12f), Quaternion.identity);
            }
            // Dashed centre line + lamp posts with emissive lanterns.
            for (var x = deckFromX + 3f; x < deckToX - 3f; x += 7f)
                batch.AddBox(p.LaneLine, new Vector3(x, deckY + 0.62f, z),
                    new Vector3(3.2f, 0.05f, 0.18f), Quaternion.identity);
            for (var x = deckFromX + 10f; x < deckToX; x += 22f)
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    var basePoint = new Vector3(x, deckY + 0.6f, z + side * 4.9f);
                    batch.AddCylinder(p.LampIron, basePoint, basePoint + Vector3.up * 4.4f, 0.09f, 7);
                    batch.AddBox(p.LampGlow, basePoint + Vector3.up * 4.75f,
                        new Vector3(0.36f, 0.48f, 0.36f), Quaternion.identity);
                }
            }

            // Two parabolic arch ribs (main span over the river, smaller span
            // toward the far bank) with hangers down to the deck.
            Arch(batch, p, z, centreX: 96f, halfSpan: 68f, peakY: 27f, deckY);
            Arch(batch, p, z, centreX: 182f, halfSpan: 30f, peakY: 19f, deckY);

            // Piers in the water + west abutment on the city side.
            // First pier at x=56 (quay/water edge): at the old x=30 the
            // pier cylinders stood 2.5-5.7 m from the centreline, inside
            // the drivable road where it curves under the bridge.
            foreach (var pierX in new[] { 56f, 62f, 130f, 162f, 202f })
            {
                foreach (var side in new[] { -1f, 1f })
                    batch.AddCylinder(p.QuayStone,
                        new Vector3(pierX, WaterY - 0.5f, z + side * 3.6f),
                        new Vector3(pierX, deckY - 0.4f, z + side * 3.6f), 1.15f, 10);
                batch.AddBox(p.QuayStone, new Vector3(pierX, deckY - 1.1f, z),
                    new Vector3(2.6f, 1.0f, 10.5f), Quaternion.identity);
            }
            // Slim abutment wall: the old 4.5 x 11.5 m block reached
            // 8.0 m from the south sweeper centreline, inside the
            // corridor; this footprint stays >= 10.2 m clear.
            batch.AddBox(p.QuayStone, new Vector3(deckFromX + 1.5f, deckY * 0.5f, z),
                new Vector3(3f, deckY, 7f), Quaternion.identity);
            // Stair tower where the bridge meets the corniche promenade.
            // x=51.5: at the old x=48 the south tower's corner reached
            // 7.2 m from the start-approach centreline.
            var stair = new Vector3(51.5f, 0f, z + 8.5f);
            batch.AddBox(p.BridgeSteel, stair + Vector3.up * (deckY * 0.5f),
                new Vector3(3.2f, deckY, 3.2f), Quaternion.identity);
            batch.AddCone(p.BridgeAccent, stair + Vector3.up * deckY, 2.6f, 1.8f, 4);

            // A few static cars crossing, for scale (visual only).
            for (var c = 0; c < 4; c++)
            {
                var carX = 40f + Hash(seed + c * 3) * 150f;
                var lane = c % 2 == 0 ? -2.2f : 2.2f;
                var pos = new Vector3(carX, deckY + 0.6f, z + lane);
                var rot = Quaternion.Euler(0f, lane < 0f ? 90f : -90f, 0f);
                batch.AddBox(p.BridgeCars[c % p.BridgeCars.Length],
                    pos + Vector3.up * 0.55f, new Vector3(1.8f, 0.75f, 4.3f), rot);
                batch.AddBox(p.CarGlass, pos + Vector3.up * 1.18f,
                    new Vector3(1.6f, 0.6f, 2.2f), rot);
                batch.AddBox(p.LampGlow, pos + rot * new Vector3(0f, 0.55f, 2.18f),
                    new Vector3(1.3f, 0.22f, 0.08f), rot);
            }
        }

        private static void Arch(
            MeshBatch batch, Palette p, float z,
            float centreX, float halfSpan, float peakY, float deckY)
        {
            const int steps = 22;
            foreach (var side in new[] { -1f, 1f })
            {
                var ribZ = z + side * 5.35f;
                var prev = ArchPoint(centreX, halfSpan, peakY, deckY, 0f, ribZ);
                for (var s = 1; s <= steps; s++)
                {
                    var point = ArchPoint(centreX, halfSpan, peakY, deckY, s / (float)steps, ribZ);
                    batch.AddBeam(p.BridgeAccent, prev, point, 0.55f);
                    // Emissive trace along the arch so it reads at dusk.
                    batch.AddBeam(p.ArchGlow,
                        prev + new Vector3(0f, 0.42f, 0f), point + new Vector3(0f, 0.42f, 0f), 0.13f);
                    prev = point;
                }
                // Hangers from arch down to deck level.
                for (var s = 2; s < steps; s += 2)
                {
                    var point = ArchPoint(centreX, halfSpan, peakY, deckY, s / (float)steps, ribZ);
                    if (point.y < deckY + 1.2f) continue;
                    batch.AddBeam(p.BridgeSteel, point,
                        new Vector3(point.x, deckY + 0.4f, ribZ), 0.10f);
                }
            }
        }

        private static Vector3 ArchPoint(
            float centreX, float halfSpan, float peakY, float deckY, float t, float z)
        {
            var x = centreX - halfSpan + t * halfSpan * 2f;
            var u = (x - centreX) / halfSpan;
            var y = deckY - 1.5f + (peakY - deckY + 1.5f) * (1f - u * u);
            return new Vector3(x, y, z);
        }

        // ------------------------------------------------------------------
        // Island + far-bank skyline silhouettes
        // ------------------------------------------------------------------

        private static void BuildFarBankAndIsland(MeshBatch batch, Palette p)
        {
            // Long green island mid-river with palms and a pavilion.
            batch.AddBox(p.IslandGreen, new Vector3(130f, WaterY + 0.55f, -6f),
                new Vector3(24f, 1.6f, 128f), Quaternion.identity);
            batch.AddBox(p.QuayStone, new Vector3(117.6f, WaterY + 0.35f, -6f),
                new Vector3(1.2f, 1.3f, 128f), Quaternion.identity);
            for (var i = 0; i < 16; i++)
            {
                var z = -62f + i * 7.6f;
                Palm(batch, p, new Vector3(122f + Hash(6100 + i) * 15f, WaterY + 1.35f, z),
                    6100 + i * 3, 1.05f);
            }
            var pavilion = new Vector3(130f, WaterY + 1.35f, 18f);
            batch.AddBox(p.Facades[1], pavilion + Vector3.up * 2.2f,
                new Vector3(10f, 4.4f, 8f), Quaternion.identity);
            batch.AddCone(p.BridgeAccent, pavilion + Vector3.up * 4.4f, 7.2f, 3.4f, 4);
            batch.AddBox(p.ShopGlow, pavilion + new Vector3(-5.06f, 2.0f, 0f),
                new Vector3(0.14f, 2.6f, 6.4f), Quaternion.identity);

            // Far bank: dark skyline silhouettes with sparse lit windows, a
            // slender tower, and a palm fringe along the water.
            batch.AddQuad(p.CityGround,
                new Vector3(208f, 0.4f, -280f), new Vector3(320f, 0.4f, -280f),
                new Vector3(320f, 0.4f, 280f), new Vector3(208f, 0.4f, 280f), flip: true);
            for (var i = 0; i < 26; i++)
            {
                var seed = 8000 + i * 23;
                var z = -190f + i * 15f + Hash(seed) * 6f;
                var x = 222f + Hash(seed + 1) * 34f;
                var height = 16f + Hash(seed + 2) * 34f;
                var width = 10f + Hash(seed + 3) * 8f;
                batch.AddBox(p.SkylineSilhouette, new Vector3(x, height * 0.5f, z),
                    new Vector3(width, height, width), Quaternion.Euler(0f, Hash(seed + 4) * 30f, 0f));
                for (var w = 0; w < 7; w++)
                {
                    if (Hash(seed + 10 + w) < 0.45f) continue;
                    batch.AddBox(p.WindowDim,
                        new Vector3(x - width * 0.52f, 4f + Hash(seed + 20 + w) * (height - 7f),
                            z + (Hash(seed + 30 + w) - 0.5f) * width * 0.8f),
                        new Vector3(0.12f, 0.9f, 0.9f), Quaternion.identity);
                }
                if (i % 2 == 0)
                    Palm(batch, p, new Vector3(211f, 0.4f, z + 5f), 8400 + i, 1.1f);
            }
            // Slender lattice-look tower with a lit crown (original silhouette).
            var tower = new Vector3(232f, 0f, -58f);
            batch.AddCylinder(p.SkylineSilhouette, tower, tower + Vector3.up * 52f, 2.6f, 8);
            batch.AddCylinder(p.SkylineSilhouette, tower + Vector3.up * 52f,
                tower + Vector3.up * 64f, 3.6f, 8);
            batch.AddCone(p.BridgeAccent, tower + Vector3.up * 64f, 3.4f, 9f, 8);
            batch.AddBox(p.ArchGlow, tower + Vector3.up * 58f,
                new Vector3(7.6f, 0.5f, 7.6f), Quaternion.identity);
        }

        // ------------------------------------------------------------------
        // Checkpoint gates + start/finish gantry
        // ------------------------------------------------------------------

        private static void BuildGatesAndGantry(
            MeshBatch batch, Palette p, Vector3[] route, Frame[] frames, Transform root)
        {
            foreach (var index in CheckpointGateIndices())
            {
                if (index == 0) continue; // gantry below
                var point = route[index];
                var right = frames[index].Right;
                var rotation = Quaternion.LookRotation(frames[index].Tangent);
                var accent = index % 12 == 0 ? p.GateGold : p.GateTeal;
                foreach (var side in new[] { -1f, 1f })
                {
                    // Behind the guardrail (was 8.4 m, base face at
                    // 7.83 m inside the shoulder, with no collider).
                    var pylon = At(point, right, side * GatePylonLateral, 0f);
                    batch.AddBox(p.GatePylon, pylon + Vector3.up * 3.1f,
                        new Vector3(0.55f, 6.2f, 0.55f), rotation);
                    batch.AddBox(accent, pylon + Vector3.up * 5.6f,
                        new Vector3(0.68f, 0.5f, 0.68f), rotation);
                    batch.AddBox(p.GatePylon, pylon + Vector3.up * 0.35f,
                        new Vector3(1.15f, 0.7f, 1.15f), rotation);
                    // Colliders exactly matching the visible base and
                    // shaft (the wider accent cap is overhead at 5.35 m+).
                    AddExactCollider(root, "Nile Gate Pylon Collision",
                        pylon + Vector3.up * 0.35f,
                        new Vector3(1.15f, 0.7f, 1.15f), rotation);
                    AddExactCollider(root, "Nile Gate Pylon Collision",
                        pylon + Vector3.up * 3.1f,
                        new Vector3(0.55f, 6.2f, 0.55f), rotation);
                }
                var beamCentre = point + Vector3.up * 6.35f;
                batch.AddBox(p.GatePylon, beamCentre,
                    new Vector3(GatePylonLateral * 2f + 0.55f, 0.5f, 0.5f), rotation);
                batch.AddBox(accent, beamCentre - Vector3.up * 0.42f,
                    new Vector3(GatePylonLateral * 2f - 0.05f, 0.34f, 0.34f), rotation);
                // Chevron arrows pointing along the racing direction.
                for (var c = -2; c <= 2; c++)
                {
                    var chevron = point + right * (c * 3.1f) + Vector3.up * 5.55f;
                    batch.AddBox(accent, chevron, new Vector3(0.34f, 1.15f, 0.18f),
                        rotation * Quaternion.Euler(0f, 0f, 38f));
                    batch.AddBox(accent, chevron + right * 0.72f, new Vector3(0.34f, 1.15f, 0.18f),
                        rotation * Quaternion.Euler(0f, 0f, -38f));
                }
            }

            // Start/finish gantry: truss towers, banner, start lights,
            // chequered line.
            var start = route[0];
            var startRight = frames[0].Right;
            var startRot = Quaternion.LookRotation(frames[0].Tangent);
            foreach (var side in new[] { -1f, 1f })
            {
                // Behind the guardrail (was 8.7 m, leg face at 8.49 m).
                var towerBase = At(start, startRight, side * StartTowerLateral, 0f);
                foreach (var leg in new[] { -0.55f, 0.55f })
                {
                    var legPos = towerBase + frames[0].Tangent * leg;
                    batch.AddBox(p.GatePylon, legPos + Vector3.up * 3.9f,
                        new Vector3(0.42f, 7.8f, 0.42f), startRot);
                    AddExactCollider(root, "Nile Start Tower Collision",
                        legPos + Vector3.up * 3.9f,
                        new Vector3(0.42f, 7.8f, 0.42f), startRot);
                }
                for (var brace = 0; brace < 4; brace++)
                {
                    var y = 1.1f + brace * 1.85f;
                    batch.AddBeam(p.BridgeSteel,
                        towerBase - frames[0].Tangent * 0.55f + Vector3.up * y,
                        towerBase + frames[0].Tangent * 0.55f + Vector3.up * (y + 1.5f), 0.14f);
                    batch.AddBeam(p.BridgeSteel,
                        towerBase + frames[0].Tangent * 0.55f + Vector3.up * y,
                        towerBase - frames[0].Tangent * 0.55f + Vector3.up * (y + 1.5f), 0.14f);
                }
                batch.AddBox(p.GateGold, towerBase + Vector3.up * 8.15f,
                    new Vector3(0.9f, 0.7f, 1.5f), startRot);
            }
            var bannerCentre = start + Vector3.up * 7.35f;
            batch.AddBox(p.GatePylon, bannerCentre,
                new Vector3(StartTowerLateral * 2f + 0.42f, 0.55f, 0.55f), startRot);
            batch.AddBox(p.BannerPanel, bannerCentre - Vector3.up * 1.05f,
                new Vector3(14.6f, 1.55f, 0.22f), startRot);
            batch.AddBox(p.GateTeal, bannerCentre - Vector3.up * 0.42f,
                new Vector3(14.6f, 0.30f, 0.26f), startRot);
            batch.AddBox(p.GateGold, bannerCentre - Vector3.up * 1.68f,
                new Vector3(14.6f, 0.30f, 0.26f), startRot);
            // Five start-light discs under the banner.
            for (var l = 0; l < 5; l++)
            {
                var disc = start + startRight * ((l - 2) * 1.7f) + Vector3.up * 5.85f;
                batch.AddDisc(l < 3 ? p.StartRed : p.StartGreen, disc, 0.34f,
                    -frames[0].Tangent, 14);
                batch.AddBox(p.GatePylon, disc + Vector3.up * 0.55f,
                    new Vector3(0.16f, 0.8f, 0.16f), startRot);
            }
            // Chequered start line across the road.
            for (var row = 0; row < 2; row++)
            {
                for (var col = 0; col < 14; col++)
                {
                    var mat = (row + col) % 2 == 0 ? p.EdgeLine : p.DrainDark;
                    var cell = start + startRight * (-6.5f + col) +
                               frames[0].Tangent * (row - 0.5f);
                    cell.y = RoadSurfaceY + 0.03f;
                    batch.AddBox(mat, cell, new Vector3(0.98f, 0.03f, 0.98f), startRot);
                }
            }
        }

        // ------------------------------------------------------------------
        // Waypoints, collision, feluccas, practical lights
        // ------------------------------------------------------------------

        private static void AddExactCollider(
            Transform root, string name, Vector3 centre, Vector3 size, Quaternion rotation)
        {
            var collision = new GameObject(name);
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(centre, rotation);
            collision.AddComponent<BoxCollider>().size = size;
        }

        private static void BuildWaypointsAndCollision(
            Transform root, TrackRuntime track, Vector3[] route, Frame[] frames)
        {
            // Land collider matching the visible city-ground quad
            // exactly (x -190..riverbank, z +/-190, top at y=0); the old
            // 260 x 340 m box also floated invisibly over the river.
            var ground = new GameObject("Nile Corniche Ground Collision");
            ground.transform.SetParent(root, false);
            ground.transform.position =
                new Vector3((-190f + RiverbankX) * 0.5f, -0.3f, 0f);
            var groundCollider = ground.AddComponent<BoxCollider>();
            groundCollider.size = new Vector3(RiverbankX + 190f, 0.6f, 380f);

            for (var i = 0; i < route.Length; i++)
            {
                var waypoint = new GameObject($"Waypoint {i:00}").transform;
                waypoint.SetParent(root, false);
                waypoint.SetPositionAndRotation(
                    route[i] + Vector3.up * 0.3f,
                    Quaternion.LookRotation(frames[i].Tangent));
                track.Waypoints.Add(waypoint);

                // Road collision slab per segment, same heights as the Cairo
                // track (top at 0.20 m) so car grounding is unchanged.
                // Width covers road + both shoulders to the guardrail
                // outer face; the old 14 m slab left the shoulder
                // unsupported (wheels dropped to the y=0 ground plane
                // under the raised sidewalk visual).
                var j = (i + 1) % route.Length;
                var centre = (route[i] + route[j]) * 0.5f;
                var direction = route[j] - route[i];
                var length = direction.magnitude;
                var collision = new GameObject($"Nile Road Collision {i:00}");
                collision.transform.SetParent(root, false);
                collision.transform.SetPositionAndRotation(
                    centre + Vector3.up * 0.06f,
                    Quaternion.LookRotation(direction.normalized));
                var collider = collision.AddComponent<BoxCollider>();
                collider.size = new Vector3(RoadCollisionWidth, 0.28f, length + 0.6f);
            }
        }

        private static void BuildFeluccas(Transform root, Palette p)
        {
            var spots = new[]
            {
                new Vector3(80f, WaterY, -42f), new Vector3(94f, WaterY, 16f),
                new Vector3(106f, WaterY, 62f), new Vector3(128f, WaterY, -100f),
                new Vector3(162f, WaterY, 34f), new Vector3(182f, WaterY, -30f),
                new Vector3(88f, WaterY, 118f), new Vector3(150f, WaterY, 96f)
            };
            var animatorHost = new GameObject("Nile Feluccas");
            animatorHost.transform.SetParent(root, false);
            var animator = animatorHost.AddComponent<NileFeluccaAnimator>();
            var boats = new Transform[spots.Length];
            for (var i = 0; i < spots.Length; i++)
            {
                var heading = Hash(9500 + i * 7) * 360f;
                var boat = new GameObject($"Felucca {i:00}").transform;
                boat.SetParent(animatorHost.transform, false);
                boat.SetPositionAndRotation(spots[i], Quaternion.Euler(0f, heading, 0f));
                var batch = new MeshBatch();
                Felucca(batch, p, 9500 + i * 13);
                batch.Flush(boat, $"Felucca {i:00} Merged");
                boats[i] = boat;
            }
            animator.Configure(boats);
        }

        private static void Felucca(MeshBatch batch, Palette p, int seed)
        {
            // Hull: tapered elongated body from stacked boxes + raised bow.
            batch.AddBox(p.HullTeal, new Vector3(0f, 0.55f, 0f),
                new Vector3(2.1f, 0.85f, 8.6f), Quaternion.identity);
            batch.AddBox(p.HullWood, new Vector3(0f, 1.02f, 0f),
                new Vector3(2.35f, 0.22f, 9.0f), Quaternion.identity);
            batch.AddBox(p.HullTeal, new Vector3(0f, 0.95f, 4.9f),
                new Vector3(1.15f, 0.8f, 1.7f), Quaternion.Euler(-18f, 0f, 0f));
            batch.AddBox(p.HullTeal, new Vector3(0f, 0.9f, -4.8f),
                new Vector3(1.3f, 0.7f, 1.5f), Quaternion.Euler(14f, 0f, 0f));
            batch.AddBox(p.HullWood, new Vector3(0f, 1.25f, -1.6f),
                new Vector3(1.7f, 0.35f, 3.4f), Quaternion.identity);
            // Mast + long diagonal lateen yard.
            var mastBase = new Vector3(0f, 1.0f, 0.6f);
            var mastTop = new Vector3(0f, 8.6f, 0.6f);
            batch.AddCylinder(p.HullWood, mastBase, mastTop, 0.11f, 7);
            var yardLow = new Vector3(0f, 2.1f, 4.6f);
            var yardHigh = new Vector3(0f, 10.4f, -4.4f);
            batch.AddCylinder(p.HullWood, yardLow, yardHigh, 0.08f, 7);
            // Triangular lateen sail, double-sided, gently bellied by a
            // second inner triangle offset to leeward.
            var clew = new Vector3(0f, 2.5f, -4.1f);
            var belly = new Vector3(0.55f, 5.6f, -0.6f);
            batch.AddTri(p.Sail, yardLow, yardHigh, belly, true);
            batch.AddTri(p.Sail, yardLow, belly, clew, true);
            batch.AddTri(p.SailShade, yardHigh, clew, belly, true);
            // Rigging lines + stern lantern.
            batch.AddBeam(p.Rigging, mastTop, new Vector3(0f, 1.5f, 5.4f), 0.035f);
            batch.AddBeam(p.Rigging, mastTop, new Vector3(0f, 1.5f, -5.2f), 0.035f);
            batch.AddBeam(p.Rigging, yardHigh, clew, 0.035f);
            batch.AddBox(p.LampGlow, new Vector3(0f, 2.05f, -5.15f),
                new Vector3(0.30f, 0.40f, 0.30f), Quaternion.identity);
            if (Hash(seed) > 0.5f)
                batch.AddBox(p.Awning, new Vector3(0f, 1.85f, -2.6f),
                    new Vector3(1.9f, 0.10f, 2.6f), Quaternion.Euler(6f, 0f, 0f));
        }

        private static void BuildPracticalLights(Transform root, Vector3[] route, Frame[] frames)
        {
            // Six warm vertex-rendered practicals: start gantry, both bridge
            // crossings, hairpin, chicane and south sweeper. Inside the Low
            // tier budget (8 enabled); CairoNightLightingPass re-budgets and
            // may promote the nearest to per-pixel.
            var indices = new[] { 0, 17, 27, 42, 57, 63 };
            for (var i = 0; i < indices.Length; i++)
            {
                var index = indices[i] % route.Length;
                var side = route[index].x > 26f ? 1f : i % 2 == 0 ? 1f : -1f;
                var position = At(route[index], frames[index].Right, side * 10.5f, 5.6f);
                var host = new GameObject($"Nile Practical Light {i:00}");
                host.transform.SetParent(root, false);
                host.transform.position = position;
                var light = host.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.72f, 0.42f);
                light.intensity = 1.35f;
                light.range = 30f;
                light.shadows = LightShadows.None;
                light.renderMode = LightRenderMode.ForceVertex;
            }
        }

        // ------------------------------------------------------------------
        // Palette (shared cached materials via RuntimeMaterials)
        // ------------------------------------------------------------------

        private sealed class Palette
        {
            public readonly Material Asphalt = Pbr("CornicheRoadPbr",
                new Color(0.16f, 0.17f, 0.22f), PbrSurface.WetRoad,
                StageGraphicsProfiles.ForStage(StageId).RoadWetness,
                0.10f, 0.85f, Color.black, Vector2.one, 0.85f)
                ?? Lit(new Color(0.16f, 0.17f, 0.22f), 0.10f, 0.55f);
            public readonly Material Gutter = Lit(new Color(0.10f, 0.11f, 0.15f), 0.05f, 0.40f);
            public readonly Material DrainDark = Lit(new Color(0.07f, 0.08f, 0.11f), 0.30f, 0.45f);
            public readonly Material EdgeLine = Lit(new Color(0.92f, 0.90f, 0.82f), 0f, 0.35f, 0.38f);
            public readonly Material LaneLine = Lit(new Color(0.85f, 0.86f, 0.84f), 0f, 0.35f, 0.30f);
            public readonly Material CentreLine = Lit(new Color(0.98f, 0.72f, 0.20f), 0f, 0.35f, 0.55f);
            public readonly Material Sidewalk = Lit(new Color(0.42f, 0.38f, 0.36f), 0.02f, 0.30f);
            public readonly Material Curb = Lit(new Color(0.55f, 0.48f, 0.42f), 0.02f, 0.32f);
            public readonly Material Promenade = Lit(new Color(0.50f, 0.42f, 0.36f), 0.02f, 0.34f);
            public readonly Material PromenadeInlay = Lit(new Color(0.24f, 0.36f, 0.40f), 0.05f, 0.40f);
            public readonly Material CityGround = Lit(new Color(0.23f, 0.20f, 0.22f), 0f, 0.16f);
            public readonly Material ParkGreen = Lit(new Color(0.13f, 0.30f, 0.18f), 0f, 0.20f);
            public readonly Material IslandGreen = Lit(new Color(0.11f, 0.27f, 0.17f), 0f, 0.22f);
            public readonly Material QuayStone = Lit(new Color(0.46f, 0.40f, 0.36f), 0.03f, 0.36f);
            public readonly Material Water = Pbr("NileWaterPbr",
                new Color(0.05f, 0.20f, 0.30f), PbrSurface.Water, 1f,
                0f, 0.95f, new Color(0.05f, 0.20f, 0.30f) * 0.16f,
                new Vector2(0.35f, 0.35f), 1f)
                ?? Lit(new Color(0.05f, 0.20f, 0.30f), 0.65f, 0.92f, 0.16f);
            public readonly Material StreakGold = Lit(new Color(1f, 0.62f, 0.22f), 0.2f, 0.8f, 1.5f);
            public readonly Material StreakCyan = Lit(new Color(0.20f, 0.80f, 0.95f), 0.2f, 0.8f, 1.3f);
            public readonly Material StreakMagenta = Lit(new Color(0.95f, 0.30f, 0.65f), 0.2f, 0.8f, 1.2f);
            public readonly Material SkyBandLow = Lit(new Color(0.98f, 0.45f, 0.20f), 0f, 0.2f, 1.15f);
            public readonly Material SkyBandMid = Lit(new Color(0.62f, 0.28f, 0.45f), 0f, 0.2f, 0.85f);
            public readonly Material SkyBandHigh = Lit(new Color(0.20f, 0.18f, 0.42f), 0f, 0.2f, 0.55f);
            public readonly Material SunDisc = Lit(new Color(1f, 0.62f, 0.28f), 0f, 0.2f, 2.4f);
            public readonly Material MoonDisc = Lit(new Color(0.92f, 0.94f, 1f), 0f, 0.2f, 1.6f);
            public readonly Material PalmTrunk = Lit(new Color(0.38f, 0.28f, 0.20f), 0f, 0.30f);
            public readonly Material PalmTrunkDark = Lit(new Color(0.28f, 0.20f, 0.15f), 0f, 0.28f);
            public readonly Material PalmFrond = Lit(new Color(0.10f, 0.34f, 0.20f), 0f, 0.32f);
            public readonly Material PalmFrondLight = Lit(new Color(0.17f, 0.46f, 0.25f), 0f, 0.36f);
            public readonly Material DateFruit = Lit(new Color(0.85f, 0.48f, 0.14f), 0f, 0.40f, 0.25f);
            public readonly Material LampIron = Lit(new Color(0.13f, 0.20f, 0.22f), 0.45f, 0.55f);
            public readonly Material LampGlow = Lit(new Color(1f, 0.74f, 0.38f), 0.1f, 0.7f, 2.6f);
            public readonly Material RailingIron = Lit(new Color(0.10f, 0.26f, 0.28f), 0.55f, 0.60f);
            public readonly Material RoofTrim = Lit(new Color(0.36f, 0.31f, 0.30f), 0.05f, 0.35f);
            public readonly Material RoofTank = Lit(new Color(0.22f, 0.24f, 0.28f), 0.35f, 0.50f);
            public readonly Material WindowWarm = Lit(new Color(1f, 0.72f, 0.34f), 0.1f, 0.7f, 1.9f);
            public readonly Material WindowDim = Lit(new Color(0.85f, 0.58f, 0.30f), 0.1f, 0.7f, 0.85f);
            public readonly Material WindowCyan = Lit(new Color(0.45f, 0.85f, 0.95f), 0.1f, 0.7f, 1.6f);
            public readonly Material ShopGlow = Lit(new Color(1f, 0.80f, 0.48f), 0.1f, 0.7f, 1.45f);
            public readonly Material Awning = Lit(new Color(0.55f, 0.18f, 0.22f), 0f, 0.35f);
            public readonly Material BridgeSteel = Lit(new Color(0.30f, 0.38f, 0.44f), 0.55f, 0.60f);
            public readonly Material BridgeAccent = Lit(new Color(0.10f, 0.42f, 0.48f), 0.45f, 0.62f);
            public readonly Material ArchGlow = Lit(new Color(0.25f, 0.90f, 0.95f), 0.2f, 0.8f, 2.2f);
            public readonly Material SkylineSilhouette = Lit(new Color(0.16f, 0.17f, 0.30f), 0.05f, 0.30f);
            public readonly Material GatePylon = Lit(new Color(0.16f, 0.22f, 0.28f), 0.40f, 0.55f);
            public readonly Material GateTeal = Lit(new Color(0.10f, 0.85f, 0.85f), 0.2f, 0.8f, 2.4f);
            public readonly Material GateGold = Lit(new Color(1f, 0.66f, 0.18f), 0.2f, 0.8f, 2.4f);
            public readonly Material BannerPanel = Lit(new Color(0.07f, 0.30f, 0.36f), 0.15f, 0.50f, 0.35f);
            public readonly Material StartRed = Lit(new Color(1f, 0.16f, 0.14f), 0.1f, 0.7f, 2.6f);
            public readonly Material StartGreen = Lit(new Color(0.20f, 1f, 0.42f), 0.1f, 0.7f, 2.6f);
            public readonly Material HullTeal = Lit(new Color(0.08f, 0.34f, 0.38f), 0.15f, 0.50f);
            public readonly Material HullWood = Lit(new Color(0.42f, 0.29f, 0.18f), 0f, 0.38f);
            public readonly Material Sail = Lit(new Color(0.96f, 0.90f, 0.78f), 0f, 0.30f, 0.42f);
            public readonly Material SailShade = Lit(new Color(0.82f, 0.74f, 0.60f), 0f, 0.30f, 0.30f);
            public readonly Material Rigging = Lit(new Color(0.12f, 0.11f, 0.12f), 0f, 0.30f);
            public readonly Material CarGlass = Pbr("CornicheGlassPbr",
                new Color(0.12f, 0.20f, 0.30f), PbrSurface.Glass, 0.5f,
                0.10f, 0.92f, Color.black, Vector2.one, 0.9f)
                ?? Lit(new Color(0.12f, 0.20f, 0.30f), 0.60f, 0.85f);

            public readonly Material[] Facades =
            {
                Lit(new Color(0.52f, 0.42f, 0.34f), 0.05f, 0.34f),
                Lit(new Color(0.46f, 0.38f, 0.36f), 0.05f, 0.34f),
                Lit(new Color(0.40f, 0.36f, 0.40f), 0.05f, 0.34f),
                Lit(new Color(0.56f, 0.46f, 0.36f), 0.05f, 0.34f),
                Lit(new Color(0.38f, 0.34f, 0.32f), 0.05f, 0.34f)
            };

            public readonly Material[] BridgeCars =
            {
                Lit(new Color(0.72f, 0.74f, 0.78f), 0.35f, 0.65f),
                Lit(new Color(0.55f, 0.16f, 0.16f), 0.35f, 0.65f),
                Lit(new Color(0.16f, 0.30f, 0.48f), 0.35f, 0.65f),
                Lit(new Color(0.80f, 0.78f, 0.70f), 0.35f, 0.65f)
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
                var rotation = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f
                    ? Quaternion.LookRotation(Vector3.forward, direction)
                    : Quaternion.LookRotation(direction);
                // LookRotation puts +Z along the beam only in the second
                // branch; in the near-vertical branch +Y is the beam axis.
                var size = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f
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
    /// Dusk atmosphere for the Nile Corniche. CairoNightLightingPass rewrites
    /// fog/ambient/camera/moon every 0.5 s from its night hierarchy, so this
    /// component re-applies the stage's dusk values in LateUpdate (after that
    /// pass's Update), allocation-free. The coordinator may instead fold
    /// these values into CairoNightLightingPolicy per stage and drop this
    /// component; it only exists while this stage is built.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class NileDuskAtmosphere : MonoBehaviour
    {
        private Camera mainCamera;
        private Light moon;
        private int lookupRetryFrames;

        private void LateUpdate()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (moon == null && --lookupRetryFrames <= 0)
            {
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
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.34f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.34f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.16f, 0.20f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.30f, 0.22f, 0.38f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0026f;
            if (camera != null)
                camera.backgroundColor = new Color(0.34f, 0.24f, 0.44f);
            if (directional != null && directional.type == LightType.Directional)
            {
                // Low warm sun over the river instead of the night moon.
                directional.color = new Color(1f, 0.62f, 0.38f);
                directional.intensity = 1.45f;
                directional.transform.rotation = Quaternion.Euler(16f, -108f, 0f);
            }
        }
    }

    /// <summary>
    /// Gentle felucca bobbing/rolling. Preallocated arrays, no per-frame
    /// allocations; boats are visual only (no colliders, off the route).
    /// </summary>
    public sealed class NileFeluccaAnimator : MonoBehaviour
    {
        private Transform[] boats = Array.Empty<Transform>();
        private float[] baseY = Array.Empty<float>();
        private float[] phase = Array.Empty<float>();

        public void Configure(Transform[] feluccas)
        {
            boats = feluccas ?? Array.Empty<Transform>();
            baseY = new float[boats.Length];
            phase = new float[boats.Length];
            for (var i = 0; i < boats.Length; i++)
            {
                baseY[i] = boats[i].position.y;
                phase[i] = i * 1.37f;
            }
        }

        private void Update()
        {
            var time = Time.time;
            for (var i = 0; i < boats.Length; i++)
            {
                var boat = boats[i];
                if (boat == null) continue;
                var position = boat.position;
                position.y = baseY[i] + Mathf.Sin(time * 0.55f + phase[i]) * 0.16f;
                boat.position = position;
                var euler = boat.eulerAngles;
                euler.z = Mathf.Sin(time * 0.42f + phase[i] * 1.7f) * 2.4f;
                boat.eulerAngles = euler;
            }
        }
    }
}
