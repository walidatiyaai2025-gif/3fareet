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

        [Test]
        public void EveryStyleBuildsAllSubmeshesWithinMobileBudget()
        {
            foreach (var style in Styles)
            {
                var mesh = ProceduralCarMeshBuilder.BodyMesh(style);
                Assert.That(mesh, Is.Not.Null, style.ToString());
                Assert.That(mesh.subMeshCount,
                    Is.EqualTo(ProceduralCarMeshBuilder.BodySubmeshCount), style.ToString());
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    Assert.That(mesh.GetIndexCount(submesh), Is.GreaterThan(0),
                        $"{style} submesh {submesh} must not be empty");
                var triangles = 0;
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    triangles += (int)mesh.GetIndexCount(submesh) / 3;
                Assert.That(triangles, Is.LessThan(3500),
                    $"{style} body must stay mobile-sane, was {triangles} tris");
            }
        }

        [Test]
        public void BodyEnvelopeMatchesFactoryRigAndStaysOffTheRoad()
        {
            foreach (var style in Styles)
            {
                var bounds = ProceduralCarMeshBuilder.BodyMesh(style).bounds;
                // CarFactory collider is 1.9 x 4.1; mirrors/spoiler may
                // overhang slightly, the body must not shrink to a toy.
                Assert.That(bounds.size.z, Is.InRange(4.15f, 4.65f), style.ToString());
                Assert.That(bounds.size.x, Is.InRange(1.80f, 2.30f), style.ToString());
                Assert.That(bounds.min.y, Is.GreaterThan(0.02f),
                    $"{style} arch/splitter geometry must not sink below y=0");
                Assert.That(bounds.max.y, Is.InRange(1.25f, 1.55f),
                    $"{style} roof/spoiler height");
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
        public void WheelMeshIsRoundSpokedAndSizedToTheRig()
        {
            var mesh = ProceduralCarMeshBuilder.WheelMesh();
            Assert.That(mesh.subMeshCount,
                Is.EqualTo(ProceduralCarMeshBuilder.WheelSubmeshCount));
            for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                Assert.That(mesh.GetIndexCount(submesh), Is.GreaterThan(0));
            var bounds = mesh.bounds;
            Assert.That(bounds.size.y,
                Is.EqualTo(ProceduralCarMeshBuilder.WheelRadius * 2f).Within(.02f));
            Assert.That(bounds.size.z,
                Is.EqualTo(ProceduralCarMeshBuilder.WheelRadius * 2f).Within(.02f));
            Assert.That(bounds.size.x,
                Is.EqualTo(ProceduralCarMeshBuilder.WheelWidth).Within(.03f));
            // Pivot sits at y=.38, so the tyre must just touch y=0.
            Assert.That(.38f - bounds.extents.y, Is.InRange(-.01f, .03f));
        }

        [Test]
        public void NormalsAreFiniteAndUnitLength()
        {
            foreach (var style in Styles)
            {
                foreach (var normal in ProceduralCarMeshBuilder.BodyMesh(style).normals)
                {
                    Assert.That(float.IsNaN(normal.x + normal.y + normal.z), Is.False);
                    Assert.That(normal.magnitude, Is.InRange(.9f, 1.1f));
                }
            }
        }
    }
}
