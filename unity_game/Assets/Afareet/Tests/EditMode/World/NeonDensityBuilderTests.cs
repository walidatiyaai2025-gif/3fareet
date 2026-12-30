using Afareet.World.Environment;
using Afareet.World.NeonDensity;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>Builders emit real merged geometry (not placeholders),
    /// stay inside a triangle sanity bound per unit, and wet streaks
    /// appear only when the stage context is wet.</summary>
    public sealed class NeonDensityBuilderTests
    {
        private static NeonFrame Frame() =>
            new NeonFrame(Vector3.zero, Vector3.right, Vector3.forward);

        [TearDown]
        public void ResetWetness() => NeonDensityContext.Wetness01 = 0f;

        [Test]
        public void StorefrontEmitsDenseGeometry()
        {
            NeonDensityContext.Wetness01 = .8f;
            int total = 0;
            for (int i = 0; i < 12; i++)
            {
                var batch = new EnvironmentMeshBatch();
                NeonStorefrontBuilder.Build(batch, Frame(), 7, i, true);
                Assert.That(batch.TriangleCount, Is.GreaterThan(120), $"shop {i}");
                Assert.That(batch.TriangleCount, Is.LessThan(6500), $"shop {i}"); // incl. upper facade
                Assert.That(batch.MaterialCount,
                    Is.LessThanOrEqualTo(NeonDensityMaterials.MaterialCap));
                total += batch.TriangleCount;
            }
            Assert.That(total, Is.GreaterThan(9000));
        }

        [Test]
        public void WetStreaksOnlyWhenWet()
        {
            NeonDensityContext.Wetness01 = 0f;
            var dry = new EnvironmentMeshBatch();
            NeonGlow.GroundStreak(dry, Frame(), 0f, 0f, 4f, 8f, Color.magenta);
            Assert.That(dry.TriangleCount, Is.EqualTo(0));
            NeonDensityContext.Wetness01 = 1f;
            var wet = new EnvironmentMeshBatch();
            NeonGlow.GroundStreak(wet, Frame(), 0f, 0f, 4f, 8f, Color.magenta);
            Assert.That(wet.TriangleCount, Is.GreaterThan(0));
        }

        [Test]
        public void PropsParkedCarsAndStructuresEmitGeometry()
        {
            NeonDensityContext.Wetness01 = .8f;
            var batch = new EnvironmentMeshBatch();
            var f = Frame();
            NeonStreetProps.Lamp(batch, null, f, true);
            NeonStreetProps.Barrier(batch, null, f);
            NeonStreetProps.Cone(batch, null, f);
            NeonStreetProps.Hydrant(batch, null, f);
            NeonStreetProps.Bin(batch, null, f, 7, 1);
            NeonStreetProps.BusStop(batch, null, f, 7, 2);
            NeonStreetProps.TrafficLight(batch, null, f, 2);
            var anchors = NeonStreetProps.PowerPole(batch, null, f);
            Assert.That(anchors.Length, Is.EqualTo(5));
            NeonStreetProps.PowerLine(batch, anchors[0],
                anchors[0] + Vector3.right * 38f);
            NeonParkedCars.BuildCar(batch, f, 7, 3);
            NeonBillboardBuilder.Build(batch, f, 7, 4,
                NeonBillboardBuilder.Size.Large);
            NeonStructures.Gantry(batch, f, 9f, 7, 5);
            NeonStructures.Arch(batch, f, 9f, 7, 6);
            NeonStructures.TunnelMouth(batch, f, 9f, 26f, 7, 7);
            NeonStructures.BridgeParapet(batch, f, 40f, 7, 8);
            Assert.That(batch.TriangleCount, Is.GreaterThan(1500));
            Assert.That(batch.MaterialCount,
                Is.LessThanOrEqualTo(NeonDensityMaterials.MaterialCap));
        }

        [Test]
        public void ParkedRowRespectsAvailableMeters()
        {
            var batch = new EnvironmentMeshBatch();
            float used = NeonParkedCars.BuildRow(batch, Frame(), 7, 0, 50, 30f);
            Assert.That(used, Is.LessThanOrEqualTo(30f));
            Assert.That(batch.TriangleCount, Is.GreaterThan(0));
        }

        [Test]
        public void NullBatchIsSafeEverywhere()
        {
            Assert.DoesNotThrow(() =>
            {
                NeonStorefrontBuilder.Build(null, Frame(), 7, 0, true);
                NeonBillboardBuilder.Build(null, Frame(), 7, 0,
                    NeonBillboardBuilder.Size.Small);
                NeonParkedCars.BuildCar(null, Frame(), 7, 0);
                NeonStructures.Gantry(null, Frame(), 9f, 7, 0);
                NeonGlow.GroundStreak(null, Frame(), 0f, 0f, 1f, 1f, Color.white);
            });
        }
    }
}
