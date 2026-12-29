using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// U3D-ROAD-002 / U3D-WLD-002 policy: vertical separation between the authored
    /// road, the gutter channel, the authored curb and the raised sidewalk, plus
    /// bounded foreground roadside density on that sidewalk.
    ///
    /// Geometry facts on the canonical head (measured from tracked OBJ sources):
    /// SM_Track_CairoRoad_A spans x -7..7 with a crowned surface at y .12..195;
    /// SM_Track_CairoCurb_A spans x -.34..49, y 0..43 and is placed at
    /// +/- (roadWidth/2 + .28), so the curb occupies roughly 6.94..7.77 laterally
    /// and tops out at y .43. Before this pass nothing existed beyond the curb:
    /// the street fell straight from curb top to the flat ground plane, which is
    /// a large part of why the road read as a flat strip.
    /// </summary>
    public static class CairoSidewalkGutterPolicy
    {
        // CairoTrackBuilder places waypoints .3 above the route surface.
        public const float WaypointHeightAboveRoad = .3f;

        public const float RoadHalfWidth = 7f;
        public const float RoadEdgeHeight = .12f;
        public const float CurbInnerOffset = 6.94f;
        public const float CurbOuterOffset = 7.77f;
        public const float CurbTopHeight = .43f;

        // Cross-section profile, lateral offset from route centre / height.
        // The gutter is recessed below the road edge so it reads as a channel;
        // the slope band passes behind/inside the authored curb mesh and fills
        // the curb back; the sidewalk sits above the road edge but below the
        // curb top, so all four levels stay visually distinct at speed.
        public const float GutterInnerOffset = 6.42f;
        public const float GutterInnerHeight = .135f;
        public const float GutterBottomOffset = 6.72f;
        public const float GutterBottomHeight = .07f;
        public const float GutterOuterOffset = 7.05f;
        public const float SidewalkInnerOffset = 7.8f;
        public const float SidewalkHeight = .34f;
        public const float TactileInnerOffset = 8.08f;
        public const float TactileOuterOffset = 8.38f;
        public const float TactileHeight = .352f;
        public const float SidewalkOuterOffset = 10.35f;
        public const float SidewalkDropOffset = 10.58f;
        public const float SidewalkDropHeight = .02f;
        public const float GroundSkirtOffset = 10.82f;
        public const float GroundSkirtHeight = -.06f;

        // Foreground density cadence (segments are the 72 route segments).
        public const int BollardEverySegments = 3;
        public const int PlanterEverySegments = 6;
        public const int DrainGrateEverySegments = 6;
        public const float BollardOffset = 8.72f;
        public const float PlanterOffset = 9.62f;
        public const float DrainGrateOffset = 6.72f;

        public enum Band
        {
            Gutter = 0,
            CurbBackSlope = 1,
            SidewalkInner = 2,
            Tactile = 3,
            SidewalkOuter = 4,
            OuterDrop = 5,
        }

        public const int BandCount = 6;

        /// <summary>Profile points in outward order; band i joins point i to i+1.</summary>
        public static readonly (float Offset, float Height)[] Profile =
        {
            (GutterInnerOffset, GutterInnerHeight),
            (GutterBottomOffset, GutterBottomHeight),
            (GutterOuterOffset, GutterBottomHeight),
            (SidewalkInnerOffset, SidewalkHeight),
            (TactileInnerOffset, SidewalkHeight),
            (TactileOuterOffset, TactileHeight),
            (SidewalkOuterOffset, SidewalkHeight),
            (SidewalkDropOffset, SidewalkDropHeight),
            (GroundSkirtOffset, GroundSkirtHeight),
        };

        // Band between profile point 3 (sidewalk inner) and 4 is the inner
        // sidewalk; point 4..5 tactile is raised, so the profile needs the
        // extra point below to return to sidewalk height. Kept explicit so the
        // band table and the profile can never drift apart silently.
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

            if (GutterBottomHeight >= RoadEdgeHeight)
                throw new InvalidOperationException(
                    "Gutter must stay recessed below the authored road edge.");
            if (GutterInnerOffset >= CurbInnerOffset || GutterOuterOffset <= CurbInnerOffset)
                throw new InvalidOperationException(
                    "Gutter channel must run into the authored curb face, not float beside it.");
            if (SidewalkInnerOffset < CurbOuterOffset)
                throw new InvalidOperationException(
                    "Sidewalk must start outside the authored curb, not intersect it.");
            if (SidewalkHeight <= RoadEdgeHeight || SidewalkHeight >= CurbTopHeight)
                throw new InvalidOperationException(
                    "Sidewalk must sit above the road edge and below the curb top.");
            if (TactileHeight <= SidewalkHeight || TactileHeight >= CurbTopHeight)
                throw new InvalidOperationException(
                    "Tactile band must be a small raise above the sidewalk, below curb top.");
            if (BollardOffset <= TactileOuterOffset || BollardOffset >= SidewalkOuterOffset)
                throw new InvalidOperationException("Bollards must stand on the sidewalk slab.");
            if (PlanterOffset <= BollardOffset || PlanterOffset >= SidewalkOuterOffset)
                throw new InvalidOperationException("Planters must stand on the outer sidewalk.");
            if (Mathf.Abs(DrainGrateOffset - GutterBottomOffset) > .001f)
                throw new InvalidOperationException("Drain grates must sit in the gutter channel.");
        }
    }

    /// <summary>
    /// U3D-ROAD-002 + U3D-WLD-002 runtime pass. Builds one continuous extruded
    /// gutter/sidewalk ribbon per street side from the route waypoints (shared
    /// rings, so no gaps on curves), plus merged-mesh foreground props
    /// (bollards, planters, drain grates). Self-installing like the other
    /// world passes; touches no camera/vehicle/race/bootstrap files.
    /// Original procedural geometry only. Not device/visual verified.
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
                // Gutter: dark, wet-looking channel.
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
                $"AFAREET_U3D_ROAD002_SIDEWALK_GUTTER_ACTIVE segments={waypoints.Count} sides=2 " +
                $"bands={CairoSidewalkGutterPolicy.BandCount} gutterY={CairoSidewalkGutterPolicy.GutterBottomHeight} " +
                $"sidewalkY={CairoSidewalkGutterPolicy.SidewalkHeight} curbTopY={CairoSidewalkGutterPolicy.CurbTopHeight} " +
                $"foregroundProps={propCount} verified=false");
        }

        private static Mesh BuildRibbonMesh(List<Transform> waypoints)
        {
            var profile = CairoSidewalkGutterPolicy.Profile;
            // Band index per profile segment. Profile has BandCount+3 points:
            // gutter uses two segments (inner slope + channel floor), the
            // tactile raise uses two (up + across) and returns via the outer
            // sidewalk segment, so map explicitly instead of assuming 1:1.
            var bandForSegment = new[]
            {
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
            UnityEngine.Object.Destroy(template);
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
