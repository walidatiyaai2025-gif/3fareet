using Afareet.Traffic;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Traffic
{
    public sealed class TrafficVehicleMeshBuilderTests
    {
        private static readonly TrafficVehicleMeshBuilder.TrafficLod[] Lods =
        {
            TrafficVehicleMeshBuilder.TrafficLod.High,
            TrafficVehicleMeshBuilder.TrafficLod.Medium,
            TrafficVehicleMeshBuilder.TrafficLod.Low,
        };

        [Test]
        public void EveryArchetypeAndLodBuildsWithinBudget()
        {
            for (var variant = 0; variant < CairoTrafficPolicy.VariantCount; variant++)
            foreach (var lod in Lods)
            {
                var mesh = TrafficVehicleMeshBuilder.MeshForVariant(variant, lod);
                Assert.That(mesh, Is.Not.Null, $"variant {variant} {lod}");
                Assert.That(mesh.subMeshCount,
                    Is.EqualTo(TrafficVehicleMeshBuilder.SubmeshCount));
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    Assert.That(mesh.GetIndexCount(submesh), Is.GreaterThan(0),
                        $"variant {variant} {lod} submesh {submesh} must not be empty");
                var triangles = TrafficVehicleMeshBuilder.TriangleCount(mesh);
                Assert.That(triangles,
                    Is.LessThanOrEqualTo(TrafficVehicleMeshBuilder.TriangleBudgets[(int)lod]),
                    $"variant {variant} {lod} over budget: {triangles} tris");
                Assert.That(mesh.bounds.min.y, Is.GreaterThanOrEqualTo(-.01f),
                    $"variant {variant} {lod} sinks below the street");
                Assert.That(mesh.bounds.size.z, Is.InRange(3.5f, 5.5f),
                    $"variant {variant} {lod} length scale cue");
                Assert.That(mesh.bounds.size.x, Is.InRange(1.6f, 2.2f),
                    $"variant {variant} {lod} width scale cue");
                Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
            }
        }

        [Test]
        public void LodTriangleCountsDecreaseMonotonically()
        {
            for (var variant = 0; variant < CairoTrafficPolicy.VariantCount; variant++)
            {
                var high = TrafficVehicleMeshBuilder.TriangleCount(
                    TrafficVehicleMeshBuilder.MeshForVariant(
                        variant, TrafficVehicleMeshBuilder.TrafficLod.High));
                var medium = TrafficVehicleMeshBuilder.TriangleCount(
                    TrafficVehicleMeshBuilder.MeshForVariant(
                        variant, TrafficVehicleMeshBuilder.TrafficLod.Medium));
                var low = TrafficVehicleMeshBuilder.TriangleCount(
                    TrafficVehicleMeshBuilder.MeshForVariant(
                        variant, TrafficVehicleMeshBuilder.TrafficLod.Low));
                Assert.That(high, Is.GreaterThan(medium), $"variant {variant}");
                Assert.That(medium, Is.GreaterThan(low), $"variant {variant}");
            }
        }

        [Test]
        public void ArchetypeSilhouettesAreDistinct()
        {
            // 0 sedan, 1 hatchback, 2 taxi, 3 SUV.
            var sedan = TrafficVehicleMeshBuilder.MeshForVariant(0).bounds;
            var hatch = TrafficVehicleMeshBuilder.MeshForVariant(1).bounds;
            var taxi = TrafficVehicleMeshBuilder.MeshForVariant(2).bounds;
            var suv = TrafficVehicleMeshBuilder.MeshForVariant(3).bounds;
            Assert.That(suv.max.y, Is.GreaterThan(sedan.max.y + .15f),
                "SUV must tower over the sedan");
            Assert.That(suv.size.x, Is.GreaterThan(sedan.size.x),
                "SUV must be the widest archetype");
            Assert.That(hatch.size.z, Is.LessThan(sedan.size.z - .3f),
                "hatchback must be visibly shorter than the sedan");
            Assert.That(taxi.max.y, Is.GreaterThan(sedan.max.y + .08f),
                "taxi roof sign must clear the sedan roof");
        }

        [Test]
        public void G95BodyIsSculptedNotSlabAndGlassRimAreSeparate()
        {
            Assert.That(TrafficVehicleMeshBuilder.SubmeshCount, Is.EqualTo(7));
            Assert.That(TrafficVehicleMeshBuilder.SubmeshGlass,
                Is.Not.EqualTo(TrafficVehicleMeshBuilder.SubmeshDark));
            Assert.That(TrafficVehicleMeshBuilder.SubmeshRim,
                Is.Not.EqualTo(TrafficVehicleMeshBuilder.SubmeshTrim));
            for (var variant = 0; variant < CairoTrafficPolicy.VariantCount; variant++)
            {
                var mesh = TrafficVehicleMeshBuilder.MeshForVariant(
                    variant, TrafficVehicleMeshBuilder.TrafficLod.High);
                Assert.That(mesh.GetIndexCount(TrafficVehicleMeshBuilder.SubmeshGlass),
                    Is.GreaterThan(0), $"variant {variant} glass");
                Assert.That(mesh.GetIndexCount(TrafficVehicleMeshBuilder.SubmeshRim),
                    Is.GreaterThan(0), $"variant {variant} rim");
                Assert.That(mesh.GetIndexCount(TrafficVehicleMeshBuilder.SubmeshHeadlight),
                    Is.GreaterThan(0), $"variant {variant} light bar");
                Assert.That(mesh.GetIndexCount(TrafficVehicleMeshBuilder.SubmeshTaillight),
                    Is.GreaterThan(0), $"variant {variant} rear bar");
                // Taper: nose vertices are narrower than rear haunch.
                var nose = 0f; var haunch = 0f;
                foreach (var v in mesh.vertices)
                {
                    if (v.z > mesh.bounds.max.z - .25f && v.y > .45f)
                        nose = Mathf.Max(nose, Mathf.Abs(v.x));
                    if (v.z < -mesh.bounds.max.z * .55f && v.z > -mesh.bounds.max.z * .85f)
                        haunch = Mathf.Max(haunch, Mathf.Abs(v.x));
                }
                Assert.That(nose, Is.LessThan(haunch - .03f),
                    $"variant {variant} nose {nose:F2} must taper inside haunch {haunch:F2}");
            }
        }

        [Test]
        public void AppendVariantMergesTransformedCopies()
        {
            var builder = new TrafficVehicleMeshBuilder.Builder();
            TrafficVehicleMeshBuilder.AppendVariant(
                builder, 0, Matrix4x4.Translate(new Vector3(9f, 0f, 0f)));
            TrafficVehicleMeshBuilder.AppendVariant(
                builder, 3, Matrix4x4.Translate(new Vector3(-9f, 0f, 20f)));
            var mesh = builder.ToMesh("AFAREET_TRAFFIC_MERGE_TEST");
            Assert.That(mesh.subMeshCount,
                Is.EqualTo(TrafficVehicleMeshBuilder.SubmeshCount));
            Assert.That(TrafficVehicleMeshBuilder.TriangleCount(mesh),
                Is.EqualTo(builder.TriangleCount));
            Assert.That(mesh.bounds.size.x, Is.GreaterThan(15f),
                "merged copies must keep their world offsets");
            Object.DestroyImmediate(mesh);
        }
    }
}
