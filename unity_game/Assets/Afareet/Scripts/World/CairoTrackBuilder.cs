using System;
using System.Collections.Generic;
using Afareet.Rendering.AdvancedGraphics;
using UnityEngine;

namespace Afareet.World
{
    public sealed class TrackRuntime
    {
        public readonly List<Transform> Waypoints = new();

        // Q1-TRACK-001: drivable asphalt half width of this track (hero and
        // Downtown/Giza/Nile = 7 m, Ring Road = 9 m). RaceDirector derives
        // the guardrail face (half + 2.5 m shoulder), boundary monitor and
        // checkpoint trigger width from this, never from a fixed constant.
        public float RoadHalfWidthMeters = 7f;

        // True when the stage builder already created exact-face guardrail
        // colliders (Giza/Ring Road/Downtown/Nile). RaceDirector then skips
        // the generic TrackBoundary edges so no duplicate coincident wall
        // exists. The hero Cairo track leaves this false: its mitered
        // boundary wall is built by TrackBoundaryRuntimeBuilder.
        public bool OwnsGuardrailColliders;
        public Vector3 StartPosition => Waypoints[0].position + Vector3.up * 0.65f;
        public Quaternion StartRotation => Waypoints[0].rotation;
        public Vector3 GridPosition(int index) => StartPosition - Waypoints[0].forward * (index * 5f) + Waypoints[0].right * ((index % 2 == 0 ? -1 : 1) * 2.2f);
    }

    public static class CairoTrackBuilder
    {
        // Advanced graphics: neon road runes / pyramid crowns register
        // as GPU instances on Mid+ tiers; inactive collector (Low / no
        // instancing support) keeps the Cube fallback meshes. Authored
        // street-kit props (lamps, barriers, buildings) are untouched.
        private static InstancedPropCollector props;

        private const int SegmentCount = 72;
        private const float EditorFallbackRadiusX = 92f;
        private const float EditorFallbackRadiusZ = 58f;

        // Q1-TRACK-001 common geometry standard (hero track): 14 m drivable
        // asphalt, 2.5 m non-collidable shoulder/rumble each side, guardrail
        // inner face at |lateral| = 9.5 m, every collidable prop/decoration
        // behind the guardrail. Public so EditMode contract tests can pin the
        // policy without instantiating the track.
        public const float RoadWidth = 14f;
        public const float RoadHalfWidth = RoadWidth * .5f;
        public const float ShoulderWidth = 2.5f;
        public const float ShoulderCenterLateral = RoadHalfWidth + ShoulderWidth * .5f;
        public const float GuardrailInnerLateral = RoadHalfWidth + ShoulderWidth;
        // Authored SM_Prop_CairoBarrier_A mesh is 2 m long (x) x .56 m thick
        // (z); rotated -90 degrees its thickness is the lateral extent.
        public const float GuardrailThickness = .56f;
        public const float GuardrailCenterLateral = GuardrailInnerLateral + GuardrailThickness * .5f;
        public const float GuardrailOuterLateral = GuardrailInnerLateral + GuardrailThickness;
        public const float NeonEdgeStripWidth = .18f;
        // The authored curb (centre 7.28 m, top y .43 m) occupies the road
        // edge itself, so the continuous neon line rides its top face just
        // outside the asphalt edge instead of being buried under the curb.
        public const float NeonEdgeCenterLateral = RoadHalfWidth + .19f;
        public const float NeonEdgeHeight = .445f;
        public const float RumbleStripWidth = .5f;
        public const float RumbleStripCenterLateral = GuardrailInnerLateral - .6f;
        // Authored lamp mesh half extent (x) is .42 m; the totem centre sits
        // clear of the guardrail outer face so the base never clips the rail.
        public const float LightTotemLateral = 10.6f;
        public const float LightTotemHalfExtent = .42f;
        public const float BuildingLateralRight = RoadWidth + 8f;
        public const float BuildingLateralLeft = RoadWidth + 10f;
        public const float BuildingMaxWidth = 10f;
        public const float FinishGatePostLateral = 10.6f;
        public const float FinishGatePostWidth = .7f;

        // Miter allowance must cover the authored curb outer face
        // (curb centre 7.28 m + .49 m mesh extent = 7.77 m), not just asphalt.
        private const float RoadJoinHalfWidth = 7.84f;
        private const float SegmentOverlap = .3f;

        /// <summary>
        /// Q1 corridor policy: a collidable object is only allowed when its
        /// innermost lateral extent stays at or behind the guardrail face.
        /// </summary>
        public static bool IsBehindGuardrail(float centerLateral, float halfExtent) =>
            Mathf.Abs(centerLateral) - Mathf.Abs(halfExtent) >= GuardrailInnerLateral - .001f;

        public static TrackRuntime Build(Transform parent)
        {
            var track = new TrackRuntime();
            var root = new GameObject("CAIRO NIGHT RUN // 3FAREET").transform;
            root.SetParent(parent);
            props = new InstancedPropCollector("cairo_night");
            CreateGround(root);

            var route = ResolveRoute();
            var asphalt = MaterialLibrary.Asphalt();
            var curbStone = MaterialLibrary.Concrete(new Color(.38f, .30f, .30f));
            var cyan = Emissive(new Color(0f, .72f, 1f), 4.2f);
            var purple = Emissive(new Color(.5f, .03f, .95f), 4.8f);
            var gold = Emissive(new Color(1f, .48f, .06f), 3.5f);
            var magenta = Emissive(new Color(1f, .06f, .48f), 3.8f);
            // Q1 corridor presentation owned by the builder (player builds
            // preserve authored source materials, so the dark-metal Jersey
            // face, shoulder and neon edge must not depend on the barrier
            // prefab's own material).
            var guardrailMetal = Material(new Color(.10f, .11f, .13f), .85f, .35f);
            var shoulderStone = MaterialLibrary.Concrete(new Color(.24f, .22f, .24f));
            var rumbleLight = MaterialLibrary.Concrete(new Color(.55f, .52f, .50f));
            var rumbleDark = MaterialLibrary.Concrete(new Color(.16f, .15f, .17f));

            for (var i = 0; i < SegmentCount; i++)
            {
                var previous = route[(i - 1 + SegmentCount) % SegmentCount];
                var p = route[i];
                var next = route[(i + 1) % SegmentCount];
                var after = route[(i + 2) % SegmentCount];
                var incomingDirection = (p - previous).normalized;
                var direction = (next - p).normalized;
                var outgoingDirection = (after - next).normalized;
                var startExtension = MiterExtension(incomingDirection, direction, RoadJoinHalfWidth);
                var endExtension = MiterExtension(direction, outgoingDirection, RoadJoinHalfWidth);
                var baseLength = Vector3.Distance(p, next);
                var length = baseLength + startExtension + endExtension + SegmentOverlap;
                var center = (p + next) * .5f + direction * ((endExtension - startExtension) * .5f);
                // Corridor strips (shoulder/rumble/neon/guardrail) reach out
                // to the 9.5 m guardrail face, so their miter allowance is
                // computed at that lateral offset; reusing the road-length
                // miter would open triangular gaps outside sharp turns.
                var corridorStartExtension = MiterExtension(incomingDirection, direction, GuardrailInnerLateral);
                var corridorEndExtension = MiterExtension(direction, outgoingDirection, GuardrailInnerLateral);
                var corridorLength = baseLength + corridorStartExtension + corridorEndExtension + SegmentOverlap;
                var railStart = p - direction * (corridorStartExtension + SegmentOverlap * .5f);
                var corridorCenter = railStart + direction * (corridorLength * .5f);
                var rotation = Quaternion.LookRotation(direction);
                var right = rotation * Vector3.right;
                var leftGlow = i % 3 == 0 ? purple : (i % 2 == 0 ? cyan : gold);
                var rightGlow = i % 5 == 0 ? magenta : (i % 2 == 0 ? gold : cyan);

                CreateRoadSegment(
                    root,
                    center,
                    rotation,
                    length,
                    asphalt,
                    curbStone,
                    i % 2 == 0 ? cyan : purple,
                    i);

                var waypoint = new GameObject($"Waypoint {i:00}").transform;
                waypoint.SetParent(root);
                waypoint.SetPositionAndRotation(p + Vector3.up * .3f, rotation);
                track.Waypoints.Add(waypoint);

                CreateCorridorSide(root, corridorCenter, rotation, corridorLength, 1f, cyan, leftGlow, guardrailMetal, shoulderStone, i % 2 == 0 ? rumbleLight : rumbleDark, i, "L");
                CreateCorridorSide(root, corridorCenter, rotation, corridorLength, -1f, cyan, rightGlow, guardrailMetal, shoulderStone, i % 2 == 0 ? rumbleDark : rumbleLight, i, "R");

                if (i % 6 == 0) CreateRoadRune(root, (p + next) * .5f + Vector3.up * .22f, rotation, i, purple, gold);
                if (i % 9 == 0) CreateLightTotem(root, p + right * LightTotemLateral, rotation, i % 18 == 0 ? purple : cyan);
                if (i % 4 == 0) CreateBuilding(root, p + right * BuildingLateralRight, i, gold, purple);
                if (i % 5 == 0) CreateBuilding(root, p - right * BuildingLateralLeft, i + 17, cyan, magenta);
            }

            Debug.Log("AFAREET_URAC011_MITER_JOINS_ACTIVE roadWidth=14 authoredSegments=72 railDirection=forward " +
                      $"Q1 shoulderWidth={ShoulderWidth} guardrailInnerLateral={GuardrailInnerLateral} neonEdgeLateral={RoadHalfWidth}");
            CreatePyramids(root, purple, gold);
            CreateFinishGate(root, track.Waypoints[0], cyan, purple, gold);
            props?.Flush();
            props = null;
            return track;
        }

        // Public for EditMode contract tests pinning the smooth-join policy.
        public static float MiterExtension(Vector3 fromDirection, Vector3 toDirection, float halfWidth)
        {
            if (fromDirection.sqrMagnitude < .0001f || toDirection.sqrMagnitude < .0001f) return 0f;

            fromDirection.Normalize();
            toDirection.Normalize();
            var dot = Mathf.Clamp(Vector3.Dot(fromDirection, toDirection), -1f, 1f);
            var halfAngle = Mathf.Acos(dot) * .5f;
            if (halfAngle <= .001f) return 0f;

            // A rectangular authored road/curb/barrier strip must continue beyond the
            // center-line waypoint until the two offset edges meet. Without this miter
            // allowance, wide segmented roads expose triangular holes on sharp turns.
            var required = halfWidth * Mathf.Tan(halfAngle);
            return Mathf.Min(required, halfWidth * 1.5f);
        }

        private static Vector3[] ResolveRoute()
        {
            if (CairoVerticalSliceLayout.TryLoadSampledPositions(SegmentCount, out var route, out var reason))
            {
                Debug.Log(
                    $"AFAREET_URAC011_AUTHORED_LAYOUT_ACTIVE layout={CairoVerticalSliceLayout.LayoutId} " +
                    $"controlPoints={CairoVerticalSliceLayout.RequiredControlPoints} runtimeSegments={route.Length}");
                return route;
            }

            if (!Application.isEditor)
                throw new InvalidOperationException(
                    $"AFAREET_URAC011_PLAYER_LAYOUT_REQUIRED reason={reason} ellipse-fallback-disabled");

            Debug.LogWarning(
                $"AFAREET_URAC011_EDITOR_ELLIPSE_FALLBACK_ACTIVE reason={reason} production=false");

            var fallback = new Vector3[SegmentCount];
            for (var i = 0; i < SegmentCount; i++)
            {
                var t = i / (float)SegmentCount * Mathf.PI * 2f;
                fallback[i] = EditorFallbackPoint(t);
            }
            return fallback;
        }

        private static Vector3 EditorFallbackPoint(float t) =>
            new(EditorFallbackRadiusX * Mathf.Cos(t), 0f, EditorFallbackRadiusZ * Mathf.Sin(t));

        private static void CreateGround(Transform root)
        {
            var ground = Cube(root, "Desert Ground", Vector3.down * .35f, new Vector3(260f, .5f, 210f), MaterialLibrary.Sandstone(new Color(.30f, .22f, .24f)), Quaternion.identity);
            ground.GetComponent<Collider>().isTrigger = false;
        }

        private static void CreateRoadSegment(
            Transform root,
            Vector3 center,
            Quaternion rotation,
            float length,
            Material asphalt,
            Material curbStone,
            Material accent,
            int segmentIndex)
        {
            CreateRoadCollision(root, center, rotation, length);

            if (CairoAuthoredStreetKit.TryCreateRoadSegment(root, center, rotation, length, RoadWidth, asphalt, curbStone, accent))
                return;

            if (!Application.isEditor)
            {
                Debug.LogError($"AFAREET_UART005_PLAYER_PRIMITIVE_ROAD_FALLBACK_DISABLED segment={segmentIndex}");
                return;
            }

            var road = Cube(root, $"DEV Road Blockout {segmentIndex:00}", center, new Vector3(RoadWidth, .28f, length), asphalt, rotation);
            var collider = road.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
        }

        private static void CreateRoadCollision(Transform root, Vector3 center, Quaternion rotation, float length)
        {
            var collision = new GameObject("Road Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(center + Vector3.up * .06f, rotation);
            var collider = collision.AddComponent<BoxCollider>();
            // Q1: collision supports asphalt + both 2.5 m shoulders flush to
            // the guardrail face, so using the shoulder never drops the car.
            collider.size = new Vector3(RoadWidth + ShoulderWidth * 2f, .28f, length);
            collider.center = Vector3.zero;
        }

        // One Q1 corridor side, road edge outward: continuous neon edge line
        // at 7 m, non-collidable shoulder (7 -> 9.5 m) with a rumble band,
        // then the guardrail whose inner face sits exactly at 9.5 m. The
        // builder owns the dark-metal Jersey face, top rail and neon strip;
        // TrackBoundaryRuntimeBuilder owns the mitered wall collider. The
        // authored barrier mesh is
        // placed behind that face (centre 9.78 m) as bodywork, so the wall
        // the car meets never depends on prefab collider import settings.
        private static void CreateCorridorSide(
            Transform root,
            Vector3 center,
            Quaternion rotation,
            float length,
            float sideSign,
            Material neonEdge,
            Material glow,
            Material guardrailMetal,
            Material shoulderStone,
            Material rumbleStone,
            int segmentIndex,
            string side)
        {
            var right = rotation * Vector3.right * sideSign;
            // Adjacent flat strips overlap slightly at mitered joins; a 2 mm
            // alternating lift keeps their top faces from z-fighting.
            var lift = segmentIndex % 2 * .002f;

            DecorativeCube(root, $"Q1 Shoulder {side}", center + right * ShoulderCenterLateral + Vector3.up * (.03f + lift),
                new Vector3(ShoulderWidth, .06f, length), shoulderStone, rotation);
            DecorativeCube(root, $"Q1 Rumble Strip {side}", center + right * RumbleStripCenterLateral + Vector3.up * (.065f + lift),
                new Vector3(RumbleStripWidth, .03f, length), rumbleStone, rotation);
            DecorativeCube(root, $"Q1 Neon Edge {side}", center + right * NeonEdgeCenterLateral + Vector3.up * (NeonEdgeHeight + lift),
                new Vector3(NeonEdgeStripWidth, .03f, length), neonEdge, rotation);

            // Jersey-style dark metal face + top rail + neon strip. Every
            // band's inner face is flush at GuardrailInnerLateral.
            DecorativeCube(root, $"Q1 Guardrail Face {side}", center + right * (GuardrailInnerLateral + .06f) + Vector3.up * .30f,
                new Vector3(.12f, .52f, length), guardrailMetal, rotation);
            DecorativeCube(root, $"Q1 Guardrail Neon {side}", center + right * (GuardrailInnerLateral + .02f) + Vector3.up * .60f,
                new Vector3(.04f, .07f, length), glow, rotation);
            DecorativeCube(root, $"Q1 Guardrail Top Rail {side}", center + right * (GuardrailInnerLateral + .05f) + Vector3.up * .72f,
                new Vector3(.10f, .16f, length), guardrailMetal, rotation);

            // No builder guardrail collider: TrackBoundaryRuntimeBuilder owns
            // the single mitered wall whose inner face is this visible face
            // (9.5 m). A second per-segment box here would be a duplicate
            // coincident wall with snagging joints.

            if (CairoAuthoredStreetKit.TryCreateBarrier(
                    root,
                    center + right * GuardrailCenterLateral + Vector3.up * .02f,
                    rotation * Quaternion.Euler(0f, -90f, 0f),
                    glow,
                    Mathf.Max(.5f, length / 2f)))
                return;

            if (!Application.isEditor)
            {
                Debug.LogError($"AFAREET_UART005_PLAYER_PRIMITIVE_RAIL_FALLBACK_DISABLED segment={segmentIndex} side={side}");
                return;
            }

            DecorativeCube(root, $"DEV Guardrail Body {side}", center + right * GuardrailCenterLateral + Vector3.up * .32f,
                new Vector3(GuardrailThickness, .64f, length), guardrailMetal, rotation);
        }

        private static GameObject DecorativeCube(Transform root, string name, Vector3 position, Vector3 scale, Material material, Quaternion rotation)
        {
            var obj = Cube(root, name, position, scale, material, rotation);
            StripCollider(obj);
            return obj;
        }

        private static void StripCollider(GameObject obj)
        {
            var collider = obj.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
        }

        private static void CreateRoadRune(Transform root, Vector3 position, Quaternion rotation, int seed, Material primary, Material secondary)
        {
            var mat = seed % 12 == 0 ? secondary : primary;
            PropBox(root, "Asphalt Spirit Rune", position, new Vector3(.22f, .035f, 4.2f), mat, rotation);
            PropBox(root, "Asphalt Spirit Rune Wing L", position - rotation * Vector3.right * .72f, new Vector3(.12f, .03f, 2.2f), mat, rotation * Quaternion.Euler(0f, -18f, 0f));
            PropBox(root, "Asphalt Spirit Rune Wing R", position + rotation * Vector3.right * .72f, new Vector3(.12f, .03f, 2.2f), mat, rotation * Quaternion.Euler(0f, 18f, 0f));
        }

        private static void PropBox(Transform root, string name, Vector3 position,
            Vector3 scale, Material material, Quaternion rotation)
        {
            if (props != null && props.TryAddBox(material, position, scale, rotation))
                return;
            // Decorative only: road runes sit on the racing surface and
            // pyramid crowns overhead, so the Cube fallback must never
            // leave a collidable box in the corridor (Q1 §1 rule 1).
            DecorativeCube(root, name, position, scale, material, rotation);
        }

        private static void CreateLightTotem(Transform root, Vector3 position, Quaternion rotation, Material glow)
        {
            // No companion barrier segment here: the continuous guardrail
            // already runs at 9.5 m, and a second authored barrier beside
            // the lamp would clip through it (Q1 de-clutter).
            if (CairoAuthoredStreetKit.TryCreateLamp(root, position, rotation, glow))
                return;

            if (!Application.isEditor)
            {
                Debug.LogError("AFAREET_UART005_PLAYER_PRIMITIVE_LAMP_FALLBACK_DISABLED");
                return;
            }

            DecorativeCube(root, "DEV Spirit Light Totem", position + Vector3.up * 2.2f, new Vector3(.18f, 4.4f, .18f), Material(new Color(.20f, .16f, .24f), .15f, .45f), rotation);
            DecorativeCube(root, "DEV Spirit Light Blade", position + Vector3.up * 3.8f, new Vector3(.65f, 1.6f, .12f), glow, rotation);
        }

        private static void CreateBuilding(Transform root, Vector3 position, int seed, Material windowMaterial, Material accentMaterial)
        {
            var height = 8f + (seed * 7 % 17);
            var width = 5f + (seed * 3 % 6);
            var rotation = Quaternion.Euler(0f, seed * 31f, 0f);
            CreateBuildingCollision(root, position, rotation, width, height);

            var facadeMaterial = Material(new Color(.42f, .34f, .36f), .18f, .38f);
            if (CairoAuthoredStreetKit.TryCreateBuilding(root, position, rotation, width, height, facadeMaterial, accentMaterial))
                return;

            if (!Application.isEditor)
            {
                Debug.LogError($"AFAREET_UART005_PLAYER_PRIMITIVE_BUILDING_FALLBACK_DISABLED seed={seed}");
                return;
            }

            CreateDevelopmentBuildingFallback(root, position, seed, windowMaterial, accentMaterial, width, height, rotation);
        }

        private static void CreateBuildingCollision(Transform root, Vector3 position, Quaternion rotation, float width, float height)
        {
            var collision = new GameObject("Cairo Building Collision");
            collision.transform.SetParent(root, false);
            collision.transform.SetPositionAndRotation(position + Vector3.up * height * .5f, rotation);
            var collider = collision.AddComponent<BoxCollider>();
            collider.size = new Vector3(width, height, width);
            collider.center = Vector3.zero;
        }

        private static void CreateDevelopmentBuildingFallback(
            Transform root,
            Vector3 position,
            int seed,
            Material windowMaterial,
            Material accentMaterial,
            float width,
            float height,
            Quaternion rotation)
        {
            var building = Cube(root, "DEV Cairo Building Blockout", position + Vector3.up * height * .5f, new Vector3(width, height, width), MaterialLibrary.Facade(new Color(.42f, .34f, .36f), seed % 4), rotation);
            var collider = building.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);

            for (var floor = 2; floor < height - 1; floor += 3)
                Cube(building.transform, "DEV Warm Window", new Vector3(0f, floor - height * .5f, -width * .505f), new Vector3(width * .55f, .5f, .05f), windowMaterial, Quaternion.identity, true);

            Cube(root, "DEV Roof Neon Crown", position + Vector3.up * (height + .22f), new Vector3(width * .72f, .18f, width * .72f), accentMaterial, rotation);
            if (seed % 3 == 0)
            {
                var dome = Sphere(root, "DEV Dome", position + Vector3.up * (height + 1.2f), new Vector3(width * .55f, 2.3f, width * .55f), Material(new Color(.18f, .1f, .16f), .5f, .7f));
                dome.transform.SetParent(root);
                Sphere(root, "DEV Dome Spirit Crown", position + Vector3.up * (height + 2.35f), new Vector3(.42f, .42f, .42f), accentMaterial);
            }
        }

        private static void CreatePyramids(Transform root, Material purple, Material gold)
        {
            var sandGold = Material(new Color(.52f, .28f, .12f), .15f, .4f);
            CreatePyramid(root, new Vector3(-34f, 0f, -16f), 23f, sandGold);
            CreatePyramid(root, new Vector3(-8f, 0f, -22f), 16f, sandGold);
            CreatePyramidCrown(root, new Vector3(-34f, 18.7f, -16f), 5.8f, purple);
            CreatePyramidCrown(root, new Vector3(-8f, 13f, -22f), 4.2f, gold);
        }

        private static void CreatePyramidCrown(Transform root, Vector3 position, float width, Material glow)
        {
            PropBox(root, "Pyramid Spirit Crown", position, new Vector3(width, .18f, width), glow, Quaternion.Euler(0f, 45f, 0f));
        }

        private static void CreatePyramid(Transform parent, Vector3 position, float size, Material material)
        {
            var mesh = new Mesh { name = "Procedural Pyramid" };
            var half = size * .5f;
            mesh.vertices = new[] { new Vector3(-half, 0, -half), new Vector3(half, 0, -half), new Vector3(half, 0, half), new Vector3(-half, 0, half), new Vector3(0, size * .8f, 0) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0 };
            mesh.RecalculateNormals();
            var pyramid = new GameObject("Giza Spirit Pyramid");
            pyramid.transform.SetParent(parent);
            pyramid.transform.position = position;
            pyramid.AddComponent<MeshFilter>().sharedMesh = mesh;
            pyramid.AddComponent<MeshRenderer>().material = material;
            pyramid.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static void CreateFinishGate(Transform root, Transform start, Material cyan, Material purple, Material gold)
        {
            // Posts stand behind the guardrail (were at |lateral| = 8 m,
            // collidable, inside the shoulder); the whole gate is
            // decorative so nothing overhead can collide with car/camera.
            var right = start.right;
            DecorativeCube(root, "Finish Left", start.position - right * FinishGatePostLateral + Vector3.up * 3f, new Vector3(FinishGatePostWidth, 6f, FinishGatePostWidth), gold, start.rotation);
            DecorativeCube(root, "Finish Right", start.position + right * FinishGatePostLateral + Vector3.up * 3f, new Vector3(FinishGatePostWidth, 6f, FinishGatePostWidth), purple, start.rotation);
            DecorativeCube(root, "Finish Beam", start.position + Vector3.up * 6f, new Vector3(FinishGatePostLateral * 2f + FinishGatePostWidth, .7f, .7f), cyan, start.rotation);
            DecorativeCube(root, "Finish Spirit Blade", start.position + Vector3.up * 7.15f, new Vector3(7.5f, .18f, .28f), purple, start.rotation * Quaternion.Euler(0f, 0f, 5f));
            DecorativeCube(root, "Finish Gold Blade", start.position + Vector3.up * 7.15f, new Vector3(7.5f, .18f, .28f), gold, start.rotation * Quaternion.Euler(0f, 0f, -5f));
        }

        private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 scale, Material material, Quaternion rotation, bool local = false)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            if (local) obj.transform.localPosition = position; else obj.transform.position = position;
            obj.transform.rotation = local ? parent.rotation * rotation : rotation;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().material = material;
            return obj;
        }

        private static GameObject Sphere(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            obj.name = name;
            obj.transform.SetParent(parent);
            obj.transform.position = position;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().material = material;
            return obj;
        }

        private static Material Material(Color color, float metallic, float smoothness) => RuntimeMaterials.Lit(color, metallic, smoothness);
        private static Material Emissive(Color color, float strength) => RuntimeMaterials.Lit(color, .25f, .85f, strength);
    }
}