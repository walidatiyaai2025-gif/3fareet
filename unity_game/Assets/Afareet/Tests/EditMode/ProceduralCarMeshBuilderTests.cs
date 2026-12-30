using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    public sealed class ProceduralCarMeshBuilderTests
    {
        private static readonly ProceduralCarMeshBuilder.CarStyle[] Styles =
        {
            ProceduralCarMeshBuilder.CarStyle.HeroCoupe,
            ProceduralCarMeshBuilder.CarStyle.RivalCoupe,
            ProceduralCarMeshBuilder.CarStyle.RivalMuscle,
            ProceduralCarMeshBuilder.CarStyle.RivalWedge,
        };

        private static readonly ProceduralCarMeshBuilder.CarLod[] Lods =
        {
            ProceduralCarMeshBuilder.CarLod.High,
            ProceduralCarMeshBuilder.CarLod.Medium,
            ProceduralCarMeshBuilder.CarLod.Low,
        };

        [Test]
        public void EveryStyleAndLodBuildsAllSubmeshesWithinMobileBudget()
        {
            foreach (var style in Styles)
            foreach (var lod in Lods)
            {
                var mesh = ProceduralCarMeshBuilder.BodyMesh(style, lod);
                Assert.That(mesh, Is.Not.Null, $"{style} {lod}");
                Assert.That(mesh.subMeshCount,
                    Is.EqualTo(ProceduralCarMeshBuilder.BodySubmeshCount), $"{style} {lod}");
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    Assert.That(mesh.GetIndexCount(submesh), Is.GreaterThan(0),
                        $"{style} {lod} submesh {submesh} must not be empty");
                var triangles = ProceduralCarMeshBuilder.TriangleCount(mesh);
                Assert.That(triangles,
                    Is.LessThanOrEqualTo(ProceduralCarMeshBuilder.BodyTriangleBudgets[(int)lod]),
                    $"{style} {lod} body over budget: {triangles} tris");
                // Authored detail floor: High must be a real sculpt, not
                // the old ~1.4k-tri slab.
                if (lod == ProceduralCarMeshBuilder.CarLod.High)
                    Assert.That(triangles, Is.GreaterThan(2600),
                        $"{style} High body too sparse: {triangles} tris");
            }
        }

        [Test]
        public void LodTriangleCountsDecreaseMonotonically()
        {
            foreach (var style in Styles)
            {
                var high = ProceduralCarMeshBuilder.TriangleCount(
                    ProceduralCarMeshBuilder.BodyMesh(style, ProceduralCarMeshBuilder.CarLod.High));
                var medium = ProceduralCarMeshBuilder.TriangleCount(
                    ProceduralCarMeshBuilder.BodyMesh(style, ProceduralCarMeshBuilder.CarLod.Medium));
                var low = ProceduralCarMeshBuilder.TriangleCount(
                    ProceduralCarMeshBuilder.BodyMesh(style, ProceduralCarMeshBuilder.CarLod.Low));
                Assert.That(high, Is.GreaterThan(medium), style.ToString());
                Assert.That(medium, Is.GreaterThan(low), style.ToString());
            }
            var wheelHigh = ProceduralCarMeshBuilder.TriangleCount(
                ProceduralCarMeshBuilder.WheelMesh(ProceduralCarMeshBuilder.CarLod.High));
            var wheelMedium = ProceduralCarMeshBuilder.TriangleCount(
                ProceduralCarMeshBuilder.WheelMesh(ProceduralCarMeshBuilder.CarLod.Medium));
            var wheelLow = ProceduralCarMeshBuilder.TriangleCount(
                ProceduralCarMeshBuilder.WheelMesh(ProceduralCarMeshBuilder.CarLod.Low));
            Assert.That(wheelHigh, Is.GreaterThan(wheelMedium));
            Assert.That(wheelMedium, Is.GreaterThan(wheelLow));
        }

        [Test]
        public void BodyEnvelopeMatchesFactoryRigAndStaysOffTheRoad()
        {
            foreach (var style in Styles)
            foreach (var lod in Lods)
            {
                var bounds = ProceduralCarMeshBuilder.BodyMesh(style, lod).bounds;
                // CarFactory collider is 1.9 x 4.1; mirrors/spoiler may
                // overhang slightly, the body must not shrink to a toy.
                Assert.That(bounds.size.z, Is.InRange(4.15f, 4.65f), $"{style} {lod}");
                Assert.That(bounds.size.x, Is.InRange(1.80f, 2.30f), $"{style} {lod}");
                Assert.That(bounds.min.y, Is.GreaterThan(0.02f),
                    $"{style} {lod} arch/splitter geometry must not sink below y=0");
                Assert.That(bounds.max.y, Is.InRange(1.25f, 1.55f),
                    $"{style} {lod} roof/spoiler height");
            }
        }

        [Test]
        public void RivalSilhouettesAreDistinct()
        {
            var coupe = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.RivalCoupe).bounds;
            var muscle = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.RivalMuscle).bounds;
            var wedge = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.RivalWedge).bounds;
            // Wedge wing towers over the coupe lip; muscle roof is tallest.
            Assert.That(wedge.max.y, Is.GreaterThan(coupe.max.y + .05f));
            Assert.That(muscle.max.y, Is.GreaterThan(coupe.max.y));
        }

        [Test]
        public void VertexColorsAndUvsAreAuthored()
        {
            foreach (var style in Styles)
            {
                var mesh = ProceduralCarMeshBuilder.BodyMesh(style);
                Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount), style.ToString());
                Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount), style.ToString());
                // Baked AO: some vertices are darkened below white.
                var darkened = 0;
                foreach (var color in mesh.colors)
                    if (color.r < .8f) darkened++;
                Assert.That(darkened, Is.GreaterThan(20),
                    $"{style} must carry AO/decal vertex tint");
            }
            var wheel = ProceduralCarMeshBuilder.WheelMesh();
            Assert.That(wheel.colors.Length, Is.EqualTo(wheel.vertexCount));
            Assert.That(wheel.uv.Length, Is.EqualTo(wheel.vertexCount));
        }

        [Test]
        public void WheelMeshIsRoundSpokedAndSizedToTheRig()
        {
            foreach (var lod in Lods)
            {
                var mesh = ProceduralCarMeshBuilder.WheelMesh(lod);
                Assert.That(mesh.subMeshCount,
                    Is.EqualTo(ProceduralCarMeshBuilder.WheelSubmeshCount), lod.ToString());
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    Assert.That(mesh.GetIndexCount(submesh), Is.GreaterThan(0),
                        $"{lod} wheel submesh {submesh} must not be empty");
                Assert.That(ProceduralCarMeshBuilder.TriangleCount(mesh),
                    Is.LessThanOrEqualTo(ProceduralCarMeshBuilder.WheelTriangleBudgets[(int)lod]),
                    $"{lod} wheel over budget");
                var bounds = mesh.bounds;
                Assert.That(bounds.size.y,
                    Is.EqualTo(ProceduralCarMeshBuilder.WheelRadius * 2f).Within(.03f), lod.ToString());
                Assert.That(bounds.size.z,
                    Is.EqualTo(ProceduralCarMeshBuilder.WheelRadius * 2f).Within(.03f), lod.ToString());
                Assert.That(bounds.size.x,
                    Is.EqualTo(ProceduralCarMeshBuilder.WheelWidth).Within(.04f), lod.ToString());
                // Pivot sits at y=.38, so the tyre must just touch y=0.
                Assert.That(.38f - bounds.extents.y, Is.InRange(-.02f, .03f), lod.ToString());
            }
        }

        [Test]
        public void NormalsAreFiniteAndUnitLength()
        {
            foreach (var style in Styles)
            foreach (var lod in Lods)
            {
                foreach (var normal in ProceduralCarMeshBuilder.BodyMesh(style, lod).normals)
                {
                    Assert.That(float.IsNaN(normal.x + normal.y + normal.z), Is.False);
                    Assert.That(normal.magnitude, Is.InRange(.9f, 1.1f));
                }
            }
        }

        // ---- Rear readability (playtest fix) ---------------------------

        private static System.Collections.Generic.List<Vector3> SubmeshVertices(
            Mesh mesh, int submesh)
        {
            var vertices = mesh.vertices;
            var result = new System.Collections.Generic.List<Vector3>();
            foreach (var index in mesh.GetTriangles(submesh))
                result.Add(vertices[index]);
            return result;
        }

        [Test]
        public void HeroRearFasciaBandsExistAtEveryLod()
        {
            foreach (var lod in Lods)
            {
                var mesh = ProceduralCarMeshBuilder.BodyMesh(
                    ProceduralCarMeshBuilder.CarStyle.HeroCoupe, lod);

                // Continuous full-width light bar at the tail.
                var tail = SubmeshVertices(
                    mesh, ProceduralCarMeshBuilder.SubmeshTaillight);
                var tailMinX = float.MaxValue;
                var tailMaxX = float.MinValue;
                var tailMinZ = float.MaxValue;
                foreach (var v in tail)
                {
                    tailMinX = Mathf.Min(tailMinX, v.x);
                    tailMaxX = Mathf.Max(tailMaxX, v.x);
                    tailMinZ = Mathf.Min(tailMinZ, v.z);
                }
                Assert.That(tailMaxX - tailMinX, Is.GreaterThan(1.5f),
                    $"{lod} light bar must span the tail");
                Assert.That(tailMinZ, Is.LessThan(-2.13f), lod.ToString());

                // White reverse lamps live on the headlight submesh at
                // the rear, amber indicators on the accent submesh at
                // the bar's outer ends.
                var reverse = 0;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.SubmeshHeadlight))
                    if (v.z < -2.1f) reverse++;
                Assert.That(reverse, Is.GreaterThan(0),
                    $"{lod} reverse lamps missing");
                var indicators = 0;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.SubmeshAccent))
                    if (v.z < -2.1f && Mathf.Abs(v.x) > .6f) indicators++;
                Assert.That(indicators, Is.GreaterThan(0),
                    $"{lod} indicator segments missing");

                // Bright divider/diffuser edge spans the tail and the
                // exhaust tips protrude past the diffuser face.
                var trimMinX = float.MaxValue;
                var trimMaxX = float.MinValue;
                var trimMinZ = float.MaxValue;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.SubmeshBrightTrim))
                {
                    if (v.z > -2.0f) continue;
                    trimMinX = Mathf.Min(trimMinX, v.x);
                    trimMaxX = Mathf.Max(trimMaxX, v.x);
                    trimMinZ = Mathf.Min(trimMinZ, v.z);
                }
                Assert.That(trimMaxX - trimMinX, Is.GreaterThan(1.4f),
                    $"{lod} bright rear divider/edge missing");
                Assert.That(trimMinZ, Is.LessThan(-2.26f),
                    $"{lod} exhaust tips must protrude");
            }
        }

        [Test]
        public void HeroDeckTapersBehindTheHaunches()
        {
            foreach (var lod in Lods)
            {
                var mesh = ProceduralCarMeshBuilder.BodyMesh(
                    ProceduralCarMeshBuilder.CarStyle.HeroCoupe, lod);
                var haunch = 0f;
                var tail = 0f;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.SubmeshPaint))
                {
                    if (v.z >= -1.55f && v.z <= -1.15f)
                        haunch = Mathf.Max(haunch, Mathf.Abs(v.x));
                    if (v.z < -2.05f)
                        tail = Mathf.Max(tail, Mathf.Abs(v.x));
                }
                Assert.That(haunch, Is.GreaterThan(.94f),
                    $"{lod} rear haunch must stay the widest point");
                Assert.That(haunch - tail, Is.GreaterThan(.08f),
                    $"{lod} deck must taper behind the haunches");
            }
        }

        [Test]
        public void WheelTyreBandAndSidewallRingReadFromBehind()
        {
            foreach (var lod in Lods)
            {
                var mesh = ProceduralCarMeshBuilder.WheelMesh(lod);
                var tireMinX = float.MaxValue;
                var tireMaxX = float.MinValue;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.WheelSubmeshTire))
                {
                    tireMinX = Mathf.Min(tireMinX, v.x);
                    tireMaxX = Mathf.Max(tireMaxX, v.x);
                }
                Assert.That(tireMaxX - tireMinX, Is.GreaterThan(.315f),
                    $"{lod} tyre band too narrow to read from behind");
                var rimMaxX = float.MinValue;
                foreach (var v in SubmeshVertices(
                             mesh, ProceduralCarMeshBuilder.WheelSubmeshRim))
                    rimMaxX = Mathf.Max(rimMaxX, v.x);
                Assert.That(rimMaxX, Is.GreaterThan(.159f),
                    $"{lod} sidewall ring must sit on the outer face");
            }
        }

        [Test]
        public void Hero95_SubdividedLoftAndSmoothNormals()
        {
            var high = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.HeroCoupe,
                ProceduralCarMeshBuilder.CarLod.High);
            var medium = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.HeroCoupe,
                ProceduralCarMeshBuilder.CarLod.Medium);
            var low = ProceduralCarMeshBuilder.BodyMesh(
                ProceduralCarMeshBuilder.CarStyle.HeroCoupe,
                ProceduralCarMeshBuilder.CarLod.Low);
            // Subdivided loft: denser at every step down, High is a real
            // sculpt (not the old slab), still inside the mobile budget.
            Assert.That(high.vertexCount, Is.GreaterThan(medium.vertexCount));
            Assert.That(medium.vertexCount, Is.GreaterThan(low.vertexCount));
            Assert.That(ProceduralCarMeshBuilder.TriangleCount(high),
                Is.GreaterThan(3200));
            // Angle-smoothed normals: many normals point diagonally
            // (curved panels), not just along box axes.
            var diagonal = 0;
            foreach (var n in high.normals)
                if (Mathf.Abs(n.x) > .2f && Mathf.Abs(n.y) > .2f) diagonal++;
            Assert.That(diagonal, Is.GreaterThan(200),
                "loft panels must shade smooth, not faceted");
            // Wheel: torus profile at 36 sides reads round from behind.
            var wheel = ProceduralCarMeshBuilder.WheelMesh(
                ProceduralCarMeshBuilder.CarLod.High);
            Assert.That(ProceduralCarMeshBuilder.TriangleCount(wheel),
                Is.GreaterThan(1200));
        }

        [Test]
        public void FactoryKeepsNamingContractAndWiresLodGroup()
        {
            var config = ScriptableObject.CreateInstance<ArcadeCarConfig>();
            var controller = CarFactory.CreatePlayer(
                Vector3.zero, Quaternion.identity, null, config);
            try
            {
                var root = controller.transform;
                var bodyVisual = root.Find("BodyVisual");
                Assert.That(bodyVisual, Is.Not.Null, "BodyVisual contract");
                Assert.That(bodyVisual.Find("Body"), Is.Not.Null, "Body LOD0 contract");
                Assert.That(bodyVisual.Find("Body_LOD1"), Is.Not.Null);
                Assert.That(bodyVisual.Find("Body_LOD2"), Is.Not.Null);
                foreach (var pivotName in new[]
                         { "WheelPivot FL", "WheelPivot FR", "WheelPivot RL", "WheelPivot RR" })
                {
                    var pivot = root.Find(pivotName);
                    Assert.That(pivot, Is.Not.Null, pivotName);
                    var spin = pivot.Find("WheelSpin");
                    Assert.That(spin, Is.Not.Null, $"{pivotName}/WheelSpin");
                    Assert.That(spin.Find("Wheel"), Is.Not.Null, $"{pivotName} Wheel LOD0");
                    Assert.That(spin.Find("Wheel_LOD1"), Is.Not.Null, pivotName);
                    Assert.That(spin.Find("Wheel_LOD2"), Is.Not.Null, pivotName);
                }
                var lodGroup = root.GetComponent<LODGroup>();
                Assert.That(lodGroup, Is.Not.Null, "car LODGroup");
                var lods = lodGroup.GetLODs();
                Assert.That(lods.Length, Is.EqualTo(3));
                for (var i = 0; i < lods.Length; i++)
                {
                    // Body + four wheels per level, transitions descending.
                    Assert.That(lods[i].renderers.Length, Is.EqualTo(5), $"LOD{i} renderers");
                    if (i > 0)
                        Assert.That(lods[i].screenRelativeTransitionHeight,
                            Is.LessThan(lods[i - 1].screenRelativeTransitionHeight));
                }
                // Material slots match submesh counts at LOD0.
                var bodyRenderer = bodyVisual.Find("Body").GetComponent<MeshRenderer>();
                Assert.That(bodyRenderer.sharedMaterials.Length,
                    Is.EqualTo(ProceduralCarMeshBuilder.BodySubmeshCount));
                var wheelRenderer = root.Find("WheelPivot FL/WheelSpin/Wheel")
                    .GetComponent<MeshRenderer>();
                Assert.That(wheelRenderer.sharedMaterials.Length,
                    Is.EqualTo(ProceduralCarMeshBuilder.WheelSubmeshCount));
            }
            finally
            {
                Object.DestroyImmediate(controller.gameObject);
                Object.DestroyImmediate(config);
            }
        }
    }
}
