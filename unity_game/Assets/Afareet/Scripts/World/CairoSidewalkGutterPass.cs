using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Q1-TRACK-001 (Programmer 11) cross-section, superseding the
    /// U3D-ROAD-002 / U3D-WLD-002 layout sequentially on the Q1 branch while
    /// preserving its intent: gutter channel, curb face and raised sidewalk
    /// stay vertically separated, but the whole assembly now sits BEHIND the
    /// guardrail instead of starting inside the drivable road.
    ///
    /// Q1 common standard: drivable asphalt half-width 7 m; flat
    /// shoulder/rumble strip 7 -&gt; 9.5 m (visual only, no collider, no
    /// penalty, no step); guardrail inner face at 9.5 m; gutter, curb-back
    /// slope, sidewalk, bollards and planters all have their innermost
    /// extent beyond 9.5 m. This pass adds no colliders anywhere: the ribbon
    /// and merged props are MeshFilter/MeshRenderer only, so nothing here can
    /// stop or deflect the car inside the corridor.
    ///
    /// Legacy authored geometry (measured from tracked OBJ sources, owned by
    /// CairoAuthoredStreetKit, not this pass): SM_Track_CairoRoad_A spans
    /// x -7..7, crowned y .12..195; SM_Track_CairoCurb_A spans x -.34..49,
    /// y 0..43 placed at +/-(roadWidth/2 + .28), i.e. roughly 6.94..7.77
    /// laterally topping at y .43. That curb mesh is a visual step inside the
    /// Q1 shoulder corridor; moving/removing it is the street-kit owner's
    /// Q1 slice. The Curb* constants below keep the measurement on record so
    /// the drift is explicit, but the Q1 profile no longer builds against it:
    /// the Q1 curb face is the slope from the gutter outer floor up to the
    /// sidewalk, behind the guardrail.
    /// </summary>
    public static class CairoSidewalkGutterPolicy
    {
        // CairoTrackBuilder places waypoints .3 above the route surface.
        public const float WaypointHeightAboveRoad = .3f;

        public const float RoadHalfWidth = 7f;
        public const float RoadEdgeHeight = .12f;

        // Q1 corridor: flat shoulder/rumble from road edge to guardrail face.
        public const float ShoulderInnerOffset = 7f;
        public const float RumbleOuterOffset = 7.45f;
        public const float GuardrailInnerOffset = 9.5f;
        public const float ShoulderHeight = .12f;
        // Rumble/edge band sits 5 mm proud: readable at speed, not a step.
        public const float RumbleHeight = .125f;

        // Legacy authored curb measurement (see summary); not part of the
        // Q1 profile and must not be reintroduced inside the corridor.
        public const float CurbInnerOffset = 7.0f;
        public const float CurbOuterOffset = 7.83f;
        public const float CurbTopHeight = .43f;

        // Behind-guardrail profile: recessed gutter channel at the foot of
        // the curb-back slope, then the raised sidewalk. All offsets > 9.5
        // except the gutter inner point, which starts exactly at the
        // guardrail face and slopes down away from the corridor.
        public const float GutterInnerOffset = 9.5f;
        public const float GutterInnerHeight = .12f;
        public const float GutterBottomOffset = 9.85f;
        public const float GutterBottomHeight = .07f;
        public const float GutterOuterOffset = 10.15f;
        public const float SidewalkInnerOffset = 10.55f;
        public const float SidewalkHeight = .34f;
        public const float TactileInnerOffset = 10.83f;
        public const float TactileOuterOffset = 11.13f;
        public const float TactileHeight = .352f;
        public const float SidewalkOuterOffset = 13.1f;
        public const float SidewalkDropOffset = 13.33f;
        public const float SidewalkDropHeight = .02f;
        public const float GroundSkirtOffset = 13.57f;
        public const float GroundSkirtHeight = -.06f;

        // Foreground density cadence (segments are the 72 route segments).
        public const int BollardEverySegments = 3;
        public const int PlanterEverySegments = 6;
        public const int DrainGrateEverySegments = 6;
        // Centres on the behind-guardrail sidewalk; extents checked below.
        public const float BollardOffset = 11.45f;
        public const float BollardRadius = .185f;
        public const float PlanterOffset = 12.35f;
        public const float PlanterHalfWidth = .39f;
        public const float DrainGrateOffset = 9.85f;
        public const float DrainGrateHalfWidth = .23f;

        public enum Band
        {
            RumbleEdge = 0,
            Shoulder = 1,
            Gutter = 2,
            CurbBackSlope = 3,
            SidewalkInner = 4,
            Tactile = 5,
            SidewalkOuter = 6,
            OuterDrop = 7,
        }

        public const int BandCount = 8;

        /// <summary>Profile points in outward order; band i joins point i to i+1.</summary>
        public static readonly (float Offset, float Height)[] Profile =
        {
            (ShoulderInnerOffset, ShoulderHeight),
            (RumbleOuterOffset, RumbleHeight),
            (GuardrailInnerOffset, ShoulderHeight),
            (GutterBottomOffset, GutterBottomHeight),
            (GutterOuterOffset, GutterBottomHeight),
            (SidewalkInnerOffset, SidewalkHeight),
            (TactileInnerOffset, SidewalkHeight),
            (TactileOuterOffset, TactileHeight),
            (SidewalkOuterOffset, SidewalkHeight),
            (SidewalkDropOffset, SidewalkDropHeight),
            (GroundSkirtOffset, GroundSkirtHeight),
        };

        public static int ProfilePointCount => Profile.Length;

        public static bool IsBollardSegment(int segmentIndex) =>
            segmentIndex >= 0 && segmentIndex % BollardEverySegments == 0;

        public static bool IsPlanterSegment(int segmentIndex) =>
            segmentIndex >= 0 && segmentIndex % PlanterEverySegments == 3;

        public static bool IsDrainGrateSegment(int segmentIndex) =>
            segmentIndex >= 0 && segmentIndex % DrainGrateEverySegments == 0;

        /// <summary>Bollards alternate sides so both street edges get foreground rhythm.</summary>
        public static float BollardSide(int segmentIndex) =>
            (segmentIndex / BollardEverySegments) % 2 == 0 ? 1f : -1f;

        /// <summary>
        /// Planters alternate sides per planter slot. (The previous
        /// -BollardSide(segmentIndex + 3) formula evaluated to the same side
        /// for every planter segment, so one street edge got all planters.)
        /// </summary>
        public static float PlanterSide(int segmentIndex) =>
            (segmentIndex / PlanterEverySegments) % 2 == 0 ? 1f : -1f;

        public static void ValidateContract()
        {
            if (Profile.Length != BandCount + 3)
                throw new InvalidOperationException(
                    $"Sidewalk/gutter profile has {Profile.Length} points for {BandCount} bands.");

            for (var i = 1; i < Profile.Length; i++)
                if (Profile[i].Offset <= Profile[i - 1].Offset)
                    throw new InvalidOperationException(
                        "Sidewalk/gutter profile offsets must increase outward.");

            // Q1 corridor: shoulder/rumble flat and flush with the road edge
            // from the drivable half-width to the guardrail face. No step,
            // no channel, nothing raised inside 7..9.5.
            if (Mathf.Abs(ShoulderInnerOffset - RoadHalfWidth) > .001f)
                throw new InvalidOperationException(
                    "Shoulder must start exactly at the drivable road edge.");
            if (RumbleOuterOffset <= ShoulderInnerOffset ||
                RumbleOuterOffset >= GuardrailInnerOffset)
                throw new InvalidOperationException(
                    "Rumble/edge band must lie inside the shoulder strip.");
            if (Mathf.Abs(ShoulderHeight - RoadEdgeHeight) > .001f ||
                RumbleHeight < ShoulderHeight || RumbleHeight - ShoulderHeight > .01f)
                throw new InvalidOperationException(
                    "Shoulder must be flush with the road edge; rumble band at most 1 cm proud.");
            foreach (var point in Profile)
                if (point.Offset < GuardrailInnerOffset &&
                    Mathf.Abs(point.Height - RoadEdgeHeight) > .01f)
                    throw new InvalidOperationException(
                        "No raised or recessed profile point inside the shoulder corridor.");

            // Behind the guardrail the U3D-ROAD-002 separation intent holds:
            // gutter recessed below road edge, sidewalk above it, tactile a
            // small raise, all starting at or beyond the guardrail face.
            if (GutterInnerOffset < GuardrailInnerOffset)
                throw new InvalidOperationException(
                    "Gutter must start at or behind the guardrail face.");
            if (GutterBottomHeight >= RoadEdgeHeight)
                throw new InvalidOperationException(
                    "Gutter must stay recessed below the authored road edge.");
            if (SidewalkInnerOffset <= GuardrailInnerOffset)
                throw new InvalidOperationException(
                    "Sidewalk must sit behind the guardrail, not in the shoulder.");
            if (SidewalkInnerOffset < CurbOuterOffset)
                throw new InvalidOperationException(
                    "Sidewalk must start outside the legacy authored curb, not intersect it.");
            if (SidewalkHeight <= RoadEdgeHeight || SidewalkHeight >= CurbTopHeight)
                throw new InvalidOperationException(
                    "Sidewalk must sit above the road edge and below the curb top.");
            if (TactileHeight <= SidewalkHeight || TactileHeight >= CurbTopHeight)
                throw new InvalidOperationException(
                    "Tactile band must be a small raise above the sidewalk, below curb top.");

            // Props: innermost extent (not just centre) behind the guardrail,
            // and standing on the sidewalk slab / in the gutter channel.
            if (BollardOffset - BollardRadius <= GuardrailInnerOffset)
                throw new InvalidOperationException("Bollard extent must stay behind the guardrail.");
            if (PlanterOffset - PlanterHalfWidth <= GuardrailInnerOffset)
                throw new InvalidOperationException("Planter extent must stay behind the guardrail.");
            if (DrainGrateOffset - DrainGrateHalfWidth <= GuardrailInnerOffset)
                throw new InvalidOperationException("Drain grate extent must stay behind the guardrail.");
            if (BollardOffset <= TactileOuterOffset || BollardOffset >= SidewalkOuterOffset)
                throw new InvalidOperationException("Bollards must stand on the sidewalk slab.");
            if (PlanterOffset <= BollardOffset ||
                PlanterOffset + PlanterHalfWidth >= SidewalkOuterOffset)
                throw new InvalidOperationException("Planters must stand on the outer sidewalk.");
            if (Mathf.Abs(DrainGrateOffset - GutterBottomOffset) > .001f)
                throw new InvalidOperationException("Drain grates must sit in the gutter channel.");
        }
    }

    /// <summary>
    /// Q1-TRACK-001 runtime pass (supersedes U3D-ROAD-002 layout, see policy
    /// summary). Builds one continuous extruded shoulder/gutter/sidewalk
    /// ribbon per street side from the route waypoints (shared rings, so no
    /// gaps on curves), plus merged-mesh foreground props (bollards,
    /// planters, drain grates) behind the guardrail. Adds NO colliders: the
    /// shoulder/rumble strip and everything behind it is visual only, so the
    /// 7..9.5 m corridor can never stop, deflect or penalise the car.
    /// Self-installing like the other world passes; touches no
    /// camera/vehicle/race/bootstrap files. Original procedural geometry
    /// only. Not device/visual verified.
    /// </summary>
    public sealed class CairoSidewalkGutterPass : MonoBehaviour
    {
        private const int ExpectedWaypoints = 72;
        private bool built;
        private Transform builtForAnchor;
        private Transform spawnedRoot;
        private float nextScanAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<CairoSidewalkGutterPass>() != null) return;
            var host = new GameObject("AFAREET U3D SIDEWALK GUTTER PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoSidewalkGutterPass>();
        }

        private void Update()
        {
            if (built && builtForAnchor != null) return;
            built = false;
            if (Time.unscaledTime < nextScanAt) return;
            nextScanAt = Time.unscaledTime + .5f;
            var waypoints = new List<Transform>(ExpectedWaypoints);
            for (var i = 0; i < ExpectedWaypoints; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) return;
                waypoints.Add(waypoint.transform);
            }

            try
            {
                CairoSidewalkGutterPolicy.ValidateContract();
                if (spawnedRoot != null) Destroy(spawnedRoot.gameObject);
                Build(waypoints);
                builtForAnchor = waypoints[0];
                built = true;
            }
            catch (System.Exception exception)
            {
                // Retry on the next scan gate instead of latching a
                // permanently partial sidewalk with no log.
                Debug.LogWarning(
                    $"AFAREET_U3D_ROAD002_BUILD_RETRY reason={exception.GetType().Name} verified=false");
            }
        }

        private void Build(List<Transform> waypoints)
        {
            var root = new GameObject("CAIRO SIDEWALK GUTTER // U3D-ROAD-002").transform;
            root.SetParent(transform, false);
            spawnedRoot = root;

            var materials = new[]
            {
                // Rumble/edge band: hot amber, readable as the road edge and
                // braking reference at speed (Q1 readability, not Q4 polish).
                RuntimeMaterials.Lit(new Color(1f, .34f, .04f), .1f, .6f, 1.4f),
                // Shoulder: asphalt a shade lighter than the drivable road so
                // the corridor reads as usable run-off, not racing surface.
                RuntimeMaterials.Lit(new Color(.055f, .06f, .075f), .05f, .5f),
                // Gutter: dark, wet-looking channel behind the guardrail.
                RuntimeMaterials.Lit(new Color(.016f, .02f, .032f), .35f, .82f),
                // Curb-back slope: curb stone tone.
                RuntimeMaterials.Lit(new Color(.1f, .072f, .088f), .12f, .46f),
                // Sidewalk inner: warm pavement.
                RuntimeMaterials.Lit(new Color(.16f, .128f, .118f), .05f, .38f),
                // Tactile band: muted sand/gold guidance strip.
                RuntimeMaterials.Lit(new Color(.42f, .3f, .13f), .05f, .5f),
                // Sidewalk outer: slightly darker pavement (longitudinal joint read).
                RuntimeMaterials.Lit(new Color(.132f, .106f, .1f), .05f, .38f),
                // Outer drop to ground.
                RuntimeMaterials.Lit(new Color(.07f, .056f, .062f), .05f, .3f),
            };

            var ribbon = new GameObject("Sidewalk Gutter Ribbon");
            ribbon.transform.SetParent(root, false);
            var filter = ribbon.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildRibbonMesh(waypoints);
            var renderer = ribbon.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;

            var propCount = BuildForegroundProps(root, waypoints);

            Debug.Log(
                $"AFAREET_U3D_ROAD002_SIDEWALK_GUTTER_ACTIVE q1=Q1-TRACK-001 segments={waypoints.Count} sides=2 " +
                $"bands={CairoSidewalkGutterPolicy.BandCount} shoulder={CairoSidewalkGutterPolicy.ShoulderInnerOffset}..{CairoSidewalkGutterPolicy.GuardrailInnerOffset} " +
                $"gutterY={CairoSidewalkGutterPolicy.GutterBottomHeight} sidewalkX={CairoSidewalkGutterPolicy.SidewalkInnerOffset} " +
                $"sidewalkY={CairoSidewalkGutterPolicy.SidewalkHeight} colliders=none " +
                $"foregroundProps={propCount} verified=false");
        }

        private static Mesh BuildRibbonMesh(List<Transform> waypoints)
        {
            var profile = CairoSidewalkGutterPolicy.Profile;
            // Band index per profile segment (10 segments, 8 bands): the
            // gutter uses two segments (down-slope + channel floor) and the
            // outer drop two (drop + ground skirt); map explicitly instead
            // of assuming 1:1 so profile and bands cannot drift silently.
            var bandForSegment = new[]
            {
                (int)CairoSidewalkGutterPolicy.Band.RumbleEdge,
                (int)CairoSidewalkGutterPolicy.Band.Shoulder,
                (int)CairoSidewalkGutterPolicy.Band.Gutter,
                (int)CairoSidewalkGutterPolicy.Band.Gutter,
                (int)CairoSidewalkGutterPolicy.Band.CurbBackSlope,
                (int)CairoSidewalkGutterPolicy.Band.SidewalkInner,
                (int)CairoSidewalkGutterPolicy.Band.Tactile,
                (int)CairoSidewalkGutterPolicy.Band.SidewalkOuter,
                (int)CairoSidewalkGutterPolicy.Band.OuterDrop,
                (int)CairoSidewalkGutterPolicy.Band.OuterDrop,
            };

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var submeshTriangles = new List<int>[CairoSidewalkGutterPolicy.BandCount];
            for (var b = 0; b < submeshTriangles.Length; b++)
                submeshTriangles[b] = new List<int>();

            var count = waypoints.Count;
            foreach (var side in new[] { 1f, -1f })
            {
                for (var i = 0; i < count; i++)
                {
                    var current = waypoints[i];
                    var next = waypoints[(i + 1) % count];
                    for (var p = 0; p < profile.Length - 1; p++)
                    {
                        var a = RingPoint(current, side, profile[p]);
                        var b = RingPoint(current, side, profile[p + 1]);
                        var c = RingPoint(next, side, profile[p + 1]);
                        var d = RingPoint(next, side, profile[p]);

                        var baseIndex = vertices.Count;
                        vertices.Add(a);
                        vertices.Add(b);
                        vertices.Add(c);
                        vertices.Add(d);
                        uvs.Add(new Vector2(p, i));
                        uvs.Add(new Vector2(p + 1, i));
                        uvs.Add(new Vector2(p + 1, i + 1));
                        uvs.Add(new Vector2(p, i + 1));

                        var triangles = submeshTriangles[bandForSegment[p]];
                        if (side > 0f)
                        {
                            // Outward +right, forward +z: this order faces up.
                            triangles.Add(baseIndex);
                            triangles.Add(baseIndex + 2);
                            triangles.Add(baseIndex + 1);
                            triangles.Add(baseIndex);
                            triangles.Add(baseIndex + 3);
                            triangles.Add(baseIndex + 2);
                        }
                        else
                        {
                            triangles.Add(baseIndex);
                            triangles.Add(baseIndex + 1);
                            triangles.Add(baseIndex + 2);
                            triangles.Add(baseIndex);
                            triangles.Add(baseIndex + 2);
                            triangles.Add(baseIndex + 3);
                        }
                    }
                }
            }

            var mesh = new Mesh { name = "Cairo Sidewalk Gutter Ribbon" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = submeshTriangles.Length;
            for (var b = 0; b < submeshTriangles.Length; b++)
                mesh.SetTriangles(submeshTriangles[b], b);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 RingPoint(
            Transform waypoint, float side, (float Offset, float Height) profilePoint)
        {
            var basePosition = waypoint.position -
                               Vector3.up * CairoSidewalkGutterPolicy.WaypointHeightAboveRoad;
            return basePosition +
                   waypoint.right * (side * profilePoint.Offset) +
                   Vector3.up * profilePoint.Height;
        }

        private static int BuildForegroundProps(Transform root, List<Transform> waypoints)
        {
            var bollardBodies = new List<CombineInstance>();
            var bollardCaps = new List<CombineInstance>();
            var planters = new List<CombineInstance>();
            var foliage = new List<CombineInstance>();
            var grates = new List<CombineInstance>();

            var cube = PrimitiveMesh(PrimitiveType.Cube);
            var cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            var sphere = PrimitiveMesh(PrimitiveType.Sphere);

            var propCount = 0;
            for (var i = 0; i < waypoints.Count; i++)
            {
                var waypoint = waypoints[i];
                var basePosition = waypoint.position -
                                   Vector3.up * CairoSidewalkGutterPolicy.WaypointHeightAboveRoad;
                var sidewalkY = CairoSidewalkGutterPolicy.SidewalkHeight;

                if (CairoSidewalkGutterPolicy.IsBollardSegment(i))
                {
                    var side = CairoSidewalkGutterPolicy.BollardSide(i);
                    var position = basePosition +
                                   waypoint.right * (side * CairoSidewalkGutterPolicy.BollardOffset);
                    bollardBodies.Add(Instance(cylinder, position + Vector3.up * (sidewalkY + .42f),
                        waypoint.rotation, new Vector3(.17f, .42f, .17f)));
                    bollardCaps.Add(Instance(cylinder, position + Vector3.up * (sidewalkY + .86f),
                        waypoint.rotation, new Vector3(.185f, .045f, .185f)));
                    propCount++;
                }

                if (CairoSidewalkGutterPolicy.IsPlanterSegment(i))
                {
                    var side = CairoSidewalkGutterPolicy.PlanterSide(i);
                    var position = basePosition +
                                   waypoint.right * (side * CairoSidewalkGutterPolicy.PlanterOffset);
                    planters.Add(Instance(cube, position + Vector3.up * (sidewalkY + .26f),
                        waypoint.rotation, new Vector3(.78f, .52f, 1.7f)));
                    foliage.Add(Instance(sphere, position + Vector3.up * (sidewalkY + .72f),
                        waypoint.rotation, new Vector3(.72f, .5f, 1.55f)));
                    propCount++;
                }

                if (CairoSidewalkGutterPolicy.IsDrainGrateSegment(i))
                {
                    foreach (var side in new[] { 1f, -1f })
                    {
                        var position = basePosition +
                                       waypoint.right * (side * CairoSidewalkGutterPolicy.DrainGrateOffset);
                        grates.Add(Instance(cube,
                            position + Vector3.up * (CairoSidewalkGutterPolicy.GutterBottomHeight + .012f),
                            waypoint.rotation, new Vector3(.46f, .025f, .9f)));
                        propCount++;
                    }
                }
            }

            CreateMerged(root, "Sidewalk Bollards", bollardBodies,
                RuntimeMaterials.Lit(new Color(.05f, .045f, .07f), .45f, .6f));
            CreateMerged(root, "Sidewalk Bollard Caps", bollardCaps,
                RuntimeMaterials.Lit(new Color(1f, .48f, .06f), .2f, .85f, 2.6f));
            CreateMerged(root, "Sidewalk Planters", planters,
                RuntimeMaterials.Lit(new Color(.14f, .09f, .07f), .08f, .42f));
            CreateMerged(root, "Sidewalk Planter Foliage", foliage,
                RuntimeMaterials.Lit(new Color(.035f, .14f, .07f), .02f, .55f));
            CreateMerged(root, "Gutter Drain Grates", grates,
                RuntimeMaterials.Lit(new Color(.008f, .01f, .016f), .55f, .7f));
            return propCount;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var template = GameObject.CreatePrimitive(type);
            var mesh = template.GetComponent<MeshFilter>().sharedMesh;
            // Immediate: a deferred Destroy would leave the primitive's
            // collider live at the origin for the rest of the frame.
            UnityEngine.Object.DestroyImmediate(template);
            return mesh;
        }

        private static CombineInstance Instance(
            Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale) =>
            new()
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(position, rotation, scale),
            };

        private static void CreateMerged(
            Transform root, string name, List<CombineInstance> instances, Material material)
        {
            if (instances.Count == 0) return;
            var obj = new GameObject(name);
            obj.transform.SetParent(root, false);
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(instances.ToArray(), true, true);
            mesh.RecalculateBounds();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }
    }
}
