using System;
using UnityEngine;

namespace Afareet.World.Environment
{
    /// <summary>Time-of-day identity a stage already established in its own
    /// atmosphere pass; the environment detail pass matches it, never
    /// overrides fog/ambient/camera (lighting owns those).</summary>
    public enum EnvironmentTimeOfDay
    {
        Night,
        VioletDusk,
        GoldenDusk
    }

    public enum FacadePlacement
    {
        /// <summary>Street wall on both sides of the route.</summary>
        BothSides,
        /// <summary>Only the side facing the route centroid (Nile: the river
        /// side must stay open water/promenade).</summary>
        InfieldOnly,
        /// <summary>Sparse low village houses (Giza plateau edge).</summary>
        SparseLow,
        /// <summary>Towers rising from the city floor far below an elevated
        /// deck (Ring Road).</summary>
        TowersFromGround
    }

    /// <summary>
    /// Pure-data contract for the AAA environment detail pass: per-stage
    /// profile, deterministic facade plans, distance tiers and the mobile
    /// draw-call / triangle budgets. No scene access, so EditMode tests can
    /// pin every number the runtime builder relies on.
    ///
    /// Budget rationale (mid Android, 60 fps target): the stage builders
    /// already merge scenery to roughly 40 draw calls. This pass is additive
    /// dressing, so it is capped at <see cref="MaxDrawCalls"/> merged
    /// material batches and <see cref="MaxTriangles"/> triangles, with the
    /// near-prop half farthest from the camera culled beyond
    /// <see cref="PropCullDistance"/> so typical visible cost is lower.
    /// Merged static batching is used instead of GPU instancing: every
    /// facade/prop instance is unique (window pattern, signage, wear), so
    /// one draw per material beats instanced draws per prop type, and there
    /// is zero per-frame CPU cost after build.
    /// </summary>
    public static class EnvironmentDetailPolicy
    {
        public const int MaxDrawCalls = 72;
        public const int MaxTriangles = 200000;
        public const int MaxMaterials = 48;

        /// <summary>Props chunk farther than this from the camera is hidden.</summary>
        public const float PropCullDistance = 150f;

        // ---------------------------------------------------------------
        // Gate Q1 track-clearance standard (NFS brief §0/§1/§2): hero
        // drivable asphalt half-width 7 m, non-collidable shoulder out to
        // the guardrail inner face at 9.5 m. Every collidable or visual
        // clutter prop (barrels, barriers, crates, posts, planters,
        // stalls, cones, bikes) lives behind the guardrail: its full
        // roadward extent, not just its centre, must stay beyond 9.5 m.
        // A centre-distance check alone is therefore not sufficient for
        // props whose roadward half-extent exceeds the standard clutter
        // allowance; use RequiredCentreClearance(halfExtent) per prop.
        // ---------------------------------------------------------------
        /// <summary>Hero drivable asphalt half-width (14 m road).</summary>
        public const float DrivableHalfWidth = 7f;
        /// <summary>Shoulder outer edge / guardrail inner face offset.
        /// The 2.5 m shoulder between drivable edge and guardrail is
        /// non-collidable run-off, never a prop placement zone.</summary>
        public const float GuardrailInnerFaceOffset = 9.5f;
        /// <summary>Roadward half-extent allowance for standard clutter
        /// (barrel/barrier/planter class props are all within this).</summary>
        public const float MaxStandardClutterHalfExtent = 0.7f;
        /// <summary>Minimum centre clearance from any route segment for a
        /// standard clutter prop: guardrail face + half-extent allowance,
        /// so the prop's nearest point still clears the guardrail line.
        /// Props with a larger roadward extent (kiosk awning, bus-stop
        /// roof, palm planter ring) must use RequiredCentreClearance.</summary>
        public const float MinRouteClearance =
            GuardrailInnerFaceOffset + MaxStandardClutterHalfExtent;

        /// <summary>Centre clearance a prop with the given roadward
        /// half-extent (distance from its placement centre to its nearest
        /// point toward the route, including any local toward-road offset)
        /// needs so its full extent stays behind the guardrail.</summary>
        public static float RequiredCentreClearance(float roadwardHalfExtent) =>
            GuardrailInnerFaceOffset + Mathf.Max(0f, roadwardHalfExtent);

        /// <summary>True when a prop centred this far from the route, with
        /// this roadward half-extent, lies fully behind the guardrail.</summary>
        public static bool IsFullyBehindGuardrail(float centreClearance,
            float roadwardHalfExtent) =>
            centreClearance - Mathf.Max(0f, roadwardHalfExtent) >=
            GuardrailInnerFaceOffset - 0.001f;

        // Street-prop placement centres (lateral offset from route) and
        // their audited roadward half-extents. Builders must place at
        // these offsets and clearance-check with RequiredCentreClearance
        // of the matching extent, so a hairpin's far leg is protected too.
        // Overhead-only overhangs (lamp arm/head and glow pool above 6 m,
        // palm/tree canopy) are not ground clutter; the extents below are
        // the ground footprints that must stay behind the guardrail.
        public const float LampPostOffset = 10.35f;
        public const float LampPostElevatedOffset = 10.7f;
        public const float LampPostHalfExtent = 0.30f;      // base plinth radius
        public const float BarrierOffset = 10.2f;
        public const float BarrierHalfExtent = 0.31f;       // Jersey base half-depth
        public const float ConeOffset = 10.05f;
        public const float ConeHalfExtent = 0.21f;          // base/frustum radius
        public const float BusStopOffset = 11.0f;
        public const float BusStopElevatedOffset = 11.4f;
        public const float BusStopHalfExtent = 0.93f;       // roof/neon edge toward road
        public const float KioskOffset = 12.1f;
        public const float KioskHalfExtent = 2.35f;         // awning front edge
        public const float BillboardOffset = 16.5f;
        public const float BillboardElevatedOffset = 17f;
        public const float BillboardHalfExtent = 1.02f;     // floodlight bar
        public const float ClutterOffset = 12.0f;
        public const float ClutterHalfExtent = 0.74f;        // dumpster bags / rotated blocks
        public const float ParkedBikeOffset = 10.6f;
        public const float ParkedBikeHalfExtent = 0.39f;    // stand/handlebar reach
        public const float PalmOffset = 11.6f;
        public const float PalmHalfExtent = 0.85f;          // planter ring radius
        public const float StreetTreeOffset = 11.1f;
        public const float StreetTreeHalfExtent = 0.70f;    // planter ring radius
        public const float PlanterOffset = 10.35f;
        public const float PlanterHalfExtent = 0.48f;       // hedge ellipsoid radius
        public const float SkyRadius = 330f;
        public const float SkylineNearRadius = 205f;
        public const float SkylineFarRadius = 285f;

        public sealed class StageProfile
        {
            public string StageId;
            public EnvironmentTimeOfDay TimeOfDay;
            public FacadePlacement Facades;
            /// <summary>Lateral offset of the facade street wall.</summary>
            public float FacadeOffset;
            public float FacadeMinHeight;
            public float FacadeMaxHeight;
            /// <summary>Place a facade every N waypoints per eligible side.</summary>
            public int FacadeStride;
            /// <summary>0..1 fraction of windows lit.</summary>
            public float LitWindowRatio;
            public int StarCount;
            public int CloudCount;
            public bool MoonVisible;
            public bool SunGlowVisible;
            /// <summary>Sky gradient, horizon to zenith (4 bands + cap).</summary>
            public Color[] SkyBands;
            public Color CloudBody;
            public Color CloudLit;
            public Color SkylineNear;
            public Color SkylineFar;
            public float PropDensity;   // 0..1 multiplier on prop cadence
            public float PalmDensity;
            public float GroundDetailDensity;
        }

        private static readonly StageProfile CairoNight = new StageProfile
        {
            StageId = "cairo_night", TimeOfDay = EnvironmentTimeOfDay.Night,
            Facades = FacadePlacement.BothSides, FacadeOffset = 27f,
            FacadeMinHeight = 14f, FacadeMaxHeight = 34f, FacadeStride = 3,
            LitWindowRatio = 0.52f, StarCount = 650, CloudCount = 10,
            MoonVisible = true, SunGlowVisible = false,
            SkyBands = new[]
            {
                new Color(0.16f, 0.10f, 0.30f), new Color(0.10f, 0.08f, 0.26f),
                new Color(0.06f, 0.06f, 0.20f), new Color(0.03f, 0.04f, 0.14f),
                new Color(0.02f, 0.03f, 0.10f)
            },
            CloudBody = new Color(0.10f, 0.09f, 0.20f),
            CloudLit = new Color(0.30f, 0.16f, 0.38f),
            SkylineNear = new Color(0.10f, 0.09f, 0.20f),
            SkylineFar = new Color(0.14f, 0.12f, 0.30f),
            PropDensity = 1f, PalmDensity = 0.5f, GroundDetailDensity = 1f
        };

        private static readonly StageProfile NileCorniche = new StageProfile
        {
            StageId = "nile_corniche", TimeOfDay = EnvironmentTimeOfDay.VioletDusk,
            Facades = FacadePlacement.InfieldOnly, FacadeOffset = 30f,
            FacadeMinHeight = 16f, FacadeMaxHeight = 38f, FacadeStride = 3,
            LitWindowRatio = 0.42f, StarCount = 220, CloudCount = 12,
            MoonVisible = true, SunGlowVisible = true,
            SkyBands = new[]
            {
                new Color(0.85f, 0.42f, 0.30f), new Color(0.55f, 0.30f, 0.44f),
                new Color(0.36f, 0.24f, 0.48f), new Color(0.22f, 0.18f, 0.42f),
                new Color(0.14f, 0.13f, 0.34f)
            },
            CloudBody = new Color(0.34f, 0.22f, 0.40f),
            CloudLit = new Color(0.95f, 0.52f, 0.34f),
            SkylineNear = new Color(0.20f, 0.15f, 0.32f),
            SkylineFar = new Color(0.34f, 0.24f, 0.44f),
            PropDensity = 0.8f, PalmDensity = 1f, GroundDetailDensity = 0.7f
        };

        private static readonly StageProfile Downtown = new StageProfile
        {
            StageId = "downtown", TimeOfDay = EnvironmentTimeOfDay.Night,
            Facades = FacadePlacement.BothSides, FacadeOffset = 31f,
            FacadeMinHeight = 18f, FacadeMaxHeight = 44f, FacadeStride = 3,
            LitWindowRatio = 0.58f, StarCount = 420, CloudCount = 8,
            MoonVisible = true, SunGlowVisible = false,
            SkyBands = new[]
            {
                new Color(0.20f, 0.14f, 0.34f), new Color(0.13f, 0.11f, 0.30f),
                new Color(0.08f, 0.08f, 0.24f), new Color(0.05f, 0.05f, 0.17f),
                new Color(0.03f, 0.04f, 0.12f)
            },
            CloudBody = new Color(0.13f, 0.11f, 0.24f),
            CloudLit = new Color(0.36f, 0.20f, 0.42f),
            SkylineNear = new Color(0.12f, 0.11f, 0.24f),
            SkylineFar = new Color(0.18f, 0.15f, 0.34f),
            PropDensity = 1f, PalmDensity = 0.35f, GroundDetailDensity = 1f
        };

        private static readonly StageProfile Giza = new StageProfile
        {
            StageId = "giza", TimeOfDay = EnvironmentTimeOfDay.GoldenDusk,
            Facades = FacadePlacement.SparseLow, FacadeOffset = 34f,
            FacadeMinHeight = 5f, FacadeMaxHeight = 11f, FacadeStride = 6,
            LitWindowRatio = 0.34f, StarCount = 90, CloudCount = 9,
            MoonVisible = false, SunGlowVisible = true,
            SkyBands = new[]
            {
                new Color(1.00f, 0.55f, 0.26f), new Color(0.92f, 0.48f, 0.34f),
                new Color(0.70f, 0.40f, 0.44f), new Color(0.46f, 0.32f, 0.52f),
                new Color(0.30f, 0.26f, 0.52f)
            },
            CloudBody = new Color(0.55f, 0.34f, 0.40f),
            CloudLit = new Color(1.00f, 0.62f, 0.30f),
            SkylineNear = new Color(0.42f, 0.30f, 0.34f),
            SkylineFar = new Color(0.62f, 0.40f, 0.40f),
            PropDensity = 0.55f, PalmDensity = 0.8f, GroundDetailDensity = 0.6f
        };

        private static readonly StageProfile RingRoad = new StageProfile
        {
            StageId = "ring_road", TimeOfDay = EnvironmentTimeOfDay.Night,
            Facades = FacadePlacement.TowersFromGround, FacadeOffset = 34f,
            FacadeMinHeight = 26f, FacadeMaxHeight = 62f, FacadeStride = 4,
            LitWindowRatio = 0.50f, StarCount = 560, CloudCount = 10,
            MoonVisible = true, SunGlowVisible = false,
            SkyBands = new[]
            {
                new Color(0.15f, 0.11f, 0.30f), new Color(0.10f, 0.09f, 0.26f),
                new Color(0.06f, 0.06f, 0.20f), new Color(0.04f, 0.04f, 0.15f),
                new Color(0.02f, 0.03f, 0.11f)
            },
            CloudBody = new Color(0.11f, 0.10f, 0.21f),
            CloudLit = new Color(0.28f, 0.18f, 0.40f),
            SkylineNear = new Color(0.10f, 0.10f, 0.21f),
            SkylineFar = new Color(0.15f, 0.13f, 0.31f),
            PropDensity = 0.7f, PalmDensity = 0.25f, GroundDetailDensity = 0.8f
        };

        public static readonly StageProfile[] AllProfiles =
            { CairoNight, NileCorniche, Downtown, Giza, RingRoad };

        public static StageProfile ProfileFor(string stageId)
        {
            if (!string.IsNullOrEmpty(stageId))
                for (var i = 0; i < AllProfiles.Length; i++)
                    if (string.Equals(AllProfiles[i].StageId, stageId, StringComparison.Ordinal))
                        return AllProfiles[i];
            return CairoNight;
        }

        /// <summary>Deterministic 0..1 hash; same seed, same city, every run
        /// and every device (no System.Random, no time).</summary>
        public static float Hash01(int seed)
        {
            unchecked
            {
                var x = (uint)(seed * 374761393 + 668265263);
                x = (x ^ (x >> 13)) * 1274126177u;
                return ((x ^ (x >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        public enum WindowState
        {
            Dark,
            LitWarm,
            LitCool,
            LitTelevision,
            Shuttered,
            Curtained
        }

        /// <summary>One window cell of a facade plan.</summary>
        public struct WindowCell
        {
            public WindowState State;
            public bool HasAcUnit;
            public bool HasBalcony;
            public bool HasPlant;
        }

        /// <summary>
        /// Deterministic lit-window pattern for one building. Patterns vary by
        /// seed and by floor character: a "family floor" clusters warm light,
        /// an "office floor" runs cool strips, some floors are mostly dark —
        /// so neighbouring buildings never share a window rhythm.
        /// </summary>
        public static WindowCell[,] FacadePlan(int seed, int floors, int columns, float litRatio)
        {
            floors = Mathf.Max(1, floors);
            columns = Mathf.Max(1, columns);
            litRatio = Mathf.Clamp01(litRatio);
            var plan = new WindowCell[floors, columns];
            for (var f = 0; f < floors; f++)
            {
                var floorRoll = Hash01(seed * 131 + f * 17 + 7);
                // Floor character: 0 dark, 1 family-warm, 2 office-cool, 3 mixed.
                var character = floorRoll < 0.16f ? 0 : floorRoll < 0.55f ? 1 : floorRoll < 0.75f ? 2 : 3;
                var floorLit = character == 0 ? litRatio * 0.18f
                    : character == 2 ? Mathf.Min(1f, litRatio * 1.5f)
                    : litRatio;
                for (var c = 0; c < columns; c++)
                {
                    var roll = Hash01(seed * 977 + f * 61 + c * 13 + 3);
                    var cell = new WindowCell();
                    if (roll < floorLit)
                    {
                        var kind = Hash01(seed * 389 + f * 29 + c * 7 + 11);
                        cell.State = character == 2
                            ? (kind < 0.8f ? WindowState.LitCool : WindowState.LitWarm)
                            : kind < 0.62f ? WindowState.LitWarm
                            : kind < 0.82f ? WindowState.LitCool
                            : WindowState.LitTelevision;
                    }
                    else
                    {
                        var kind = Hash01(seed * 521 + f * 37 + c * 19 + 5);
                        cell.State = kind < 0.30f ? WindowState.Shuttered
                            : kind < 0.52f ? WindowState.Curtained
                            : WindowState.Dark;
                    }
                    cell.HasAcUnit = Hash01(seed * 733 + f * 43 + c * 23 + 9) < 0.34f;
                    cell.HasBalcony = f > 0 &&
                        Hash01(seed * 811 + f * 53 + c * 31 + 13) < 0.26f;
                    cell.HasPlant = cell.HasBalcony &&
                        Hash01(seed * 907 + f * 59 + c * 41 + 17) < 0.45f;
                    plan[f, c] = cell;
                }
            }
            return plan;
        }

        /// <summary>Distance from a point to a segment, XZ plane only.
        /// Used to guarantee no dressing intrudes on any part of the route
        /// (hairpins fold the route back near itself).</summary>
        public static float DistanceToSegmentXZ(Vector3 point, Vector3 a, Vector3 b)
        {
            var abx = b.x - a.x;
            var abz = b.z - a.z;
            var lengthSq = abx * abx + abz * abz;
            var t = lengthSq < 1e-6f ? 0f
                : Mathf.Clamp01(((point.x - a.x) * abx + (point.z - a.z) * abz) / lengthSq);
            var dx = point.x - (a.x + abx * t);
            var dz = point.z - (a.z + abz * t);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static float MinDistanceToRouteXZ(Vector3 point, Vector3[] route)
        {
            if (route == null || route.Length == 0) return float.MaxValue;
            var best = float.MaxValue;
            for (var i = 0; i < route.Length; i++)
            {
                var d = DistanceToSegmentXZ(point, route[i], route[(i + 1) % route.Length]);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>
        /// Conservative pre-build estimate mirroring the builder's strides, so
        /// tests can assert the budget before any geometry exists. The builder
        /// also counts real triangles/draw calls and logs them.
        /// </summary>
        public static void EstimateCounts(StageProfile profile, int waypointCount,
            out int estimatedDrawCalls, out int estimatedTriangles)
        {
            var sides = profile.Facades == FacadePlacement.BothSides ? 2 : 1;
            var buildings = Mathf.Max(1, waypointCount / profile.FacadeStride) * sides;
            var avgFloors = Mathf.Max(2f, (profile.FacadeMinHeight + profile.FacadeMaxHeight) * 0.5f / 3.1f);
            // body+parapet+cornice ~60, windows 5 cols * floors * ~14,
            // balconies/AC ~ floors*22, shopfront+sign strokes ~190, roof ~90.
            var perBuilding = 340f + avgFloors * 92f;
            var facadeTris = buildings * perBuilding;

            var propItems = waypointCount * 2.2f * profile.PropDensity;
            var propTris = propItems * 150f;
            var vegetationTris = waypointCount * profile.PalmDensity * 420f;
            var groundTris = waypointCount * 9f * profile.GroundDetailDensity * 6f;
            var skyTris = 5 * 40 * 2 + profile.StarCount * 2 + profile.CloudCount * 260 + 220;
            var skylineTris = 96 * 14 + 1100 * 2;

            estimatedTriangles = Mathf.RoundToInt(
                facadeTris + propTris + vegetationTris + groundTris + skyTris + skylineTris);
            // Chunks: facades 1, street props 1, vegetation+ground 2
            // (distance-culled halves), sky+skyline 1. Draw calls are
            // material batches per chunk, not objects.
            estimatedDrawCalls = 64;
        }

        public static void ValidateContract()
        {
            if (AllProfiles.Length != 5)
                throw new InvalidOperationException("Expected exactly five stage profiles.");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var p in AllProfiles)
            {
                if (string.IsNullOrEmpty(p.StageId) || !seen.Add(p.StageId))
                    throw new InvalidOperationException("Duplicate/empty stage profile id.");
                if (p.SkyBands == null || p.SkyBands.Length != 5)
                    throw new InvalidOperationException($"Profile {p.StageId}: sky needs 5 bands.");
                if (p.FacadeStride < 2 || p.FacadeOffset < MinRouteClearance + 6f)
                    throw new InvalidOperationException($"Profile {p.StageId}: facade placement unsafe.");
                if (p.LitWindowRatio < 0f || p.LitWindowRatio > 1f)
                    throw new InvalidOperationException($"Profile {p.StageId}: lit ratio out of range.");
                EstimateCounts(p, 96, out var draws, out var tris);
                if (draws > MaxDrawCalls || tris > MaxTriangles)
                    throw new InvalidOperationException(
                        $"Profile {p.StageId} estimate over budget: {draws} draws, {tris} tris.");
            }
            if (SkylineFarRadius >= SkyRadius || SkyRadius > 800f)
                throw new InvalidOperationException("Sky layers must sit inside the far plane.");
            // Gate Q1: shoulder width inside the §2 2-3 m band, and every
            // street-prop placement fully behind the guardrail by extent.
            var shoulder = GuardrailInnerFaceOffset - DrivableHalfWidth;
            if (shoulder < 2f || shoulder > 3f)
                throw new InvalidOperationException(
                    $"Q1 shoulder {shoulder} m outside the 2-3 m band.");
            if (MinRouteClearance < RequiredCentreClearance(MaxStandardClutterHalfExtent))
                throw new InvalidOperationException(
                    "Q1 MinRouteClearance must cover guardrail face + clutter half-extent.");
            var placements = new[]
            {
                (LampPostOffset, LampPostHalfExtent, "lamp"),
                (LampPostElevatedOffset, LampPostHalfExtent, "lamp elevated"),
                (BarrierOffset, BarrierHalfExtent, "barrier"),
                (ConeOffset, ConeHalfExtent, "cone"),
                (BusStopOffset, BusStopHalfExtent, "bus stop"),
                (BusStopElevatedOffset, BusStopHalfExtent, "bus stop elevated"),
                (KioskOffset, KioskHalfExtent, "kiosk"),
                (BillboardOffset, BillboardHalfExtent, "billboard"),
                (BillboardElevatedOffset, BillboardHalfExtent, "billboard elevated"),
                (ClutterOffset, ClutterHalfExtent, "clutter"),
                (ParkedBikeOffset, ParkedBikeHalfExtent, "parked bike"),
                (PalmOffset, PalmHalfExtent, "palm"),
                (StreetTreeOffset, StreetTreeHalfExtent, "street tree"),
                (PlanterOffset, PlanterHalfExtent, "planter")
            };
            foreach (var (offset, halfExtent, name) in placements)
                if (!IsFullyBehindGuardrail(offset, halfExtent))
                    throw new InvalidOperationException(
                        $"Q1 placement {name} at {offset} m with half-extent " +
                        $"{halfExtent} m intrudes in front of the guardrail " +
                        $"({GuardrailInnerFaceOffset} m).");
        }
    }
}
