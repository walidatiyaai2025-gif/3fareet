using Afareet.World;
using NUnit.Framework;

namespace Afareet.Tests.World
{
    /// <summary>
    /// U3D-ROAD-002 / U3D-WLD-002: the gutter must stay recessed below the
    /// authored road edge, the sidewalk raised above it but below the authored
    /// curb top, and foreground props must stand on the slab at a bounded,
    /// deterministic cadence. Bounds come from the tracked road/curb OBJ
    /// sources (road y .12..195 x +/-7; curb y 0..43 placed at +/-7.28).
    /// </summary>
    public sealed class CairoSidewalkGutterPolicyTests
    {
        [Test]
        public void ContractIsInternallyValid()
        {
            Assert.DoesNotThrow(CairoSidewalkGutterPolicy.ValidateContract);
        }

        [Test]
        public void VerticalLevelsStaySeparated()
        {
            Assert.That(CairoSidewalkGutterPolicy.GutterBottomHeight,
                Is.LessThan(CairoSidewalkGutterPolicy.RoadEdgeHeight),
                "Gutter channel must read as recessed below the road edge.");
            Assert.That(CairoSidewalkGutterPolicy.SidewalkHeight,
                Is.GreaterThan(CairoSidewalkGutterPolicy.RoadEdgeHeight));
            Assert.That(CairoSidewalkGutterPolicy.SidewalkHeight,
                Is.LessThan(CairoSidewalkGutterPolicy.CurbTopHeight),
                "Sidewalk must not swallow the authored curb silhouette.");
            Assert.That(CairoSidewalkGutterPolicy.TactileHeight,
                Is.GreaterThan(CairoSidewalkGutterPolicy.SidewalkHeight));
            Assert.That(CairoSidewalkGutterPolicy.TactileHeight,
                Is.LessThan(CairoSidewalkGutterPolicy.CurbTopHeight));
        }

        [Test]
        public void ProfileRunsOutwardFromGutterToGroundSkirt()
        {
            var profile = CairoSidewalkGutterPolicy.Profile;
            for (var i = 1; i < profile.Length; i++)
                Assert.That(profile[i].Offset, Is.GreaterThan(profile[i - 1].Offset),
                    $"Profile point {i} must sit further from the route centre.");

            Assert.That(profile[0].Offset,
                Is.LessThan(CairoSidewalkGutterPolicy.CurbInnerOffset),
                "Gutter starts inside the curb face.");
            Assert.That(CairoSidewalkGutterPolicy.SidewalkInnerOffset,
                Is.GreaterThanOrEqualTo(CairoSidewalkGutterPolicy.CurbOuterOffset),
                "Sidewalk starts outside the authored curb.");
            Assert.That(profile[^1].Height, Is.LessThan(0f),
                "Outer skirt must dive below ground so no floating edge shows.");
        }

        [Test]
        public void ForegroundPropsStandOnTheSidewalkSlab()
        {
            Assert.That(CairoSidewalkGutterPolicy.BollardOffset,
                Is.InRange(CairoSidewalkGutterPolicy.TactileOuterOffset,
                    CairoSidewalkGutterPolicy.SidewalkOuterOffset));
            Assert.That(CairoSidewalkGutterPolicy.PlanterOffset,
                Is.InRange(CairoSidewalkGutterPolicy.BollardOffset,
                    CairoSidewalkGutterPolicy.SidewalkOuterOffset));
            Assert.That(CairoSidewalkGutterPolicy.DrainGrateOffset,
                Is.EqualTo(CairoSidewalkGutterPolicy.GutterBottomOffset).Within(.001f));
        }

        [Test]
        public void PropCadenceIsBoundedAndDeterministicOver72Segments()
        {
            var bollards = 0;
            var planters = 0;
            var grates = 0;
            for (var i = 0; i < 72; i++)
            {
                if (CairoSidewalkGutterPolicy.IsBollardSegment(i)) bollards++;
                if (CairoSidewalkGutterPolicy.IsPlanterSegment(i)) planters++;
                if (CairoSidewalkGutterPolicy.IsDrainGrateSegment(i)) grates += 2;
            }

            Assert.That(bollards, Is.EqualTo(24));
            Assert.That(planters, Is.EqualTo(12));
            Assert.That(grates, Is.EqualTo(24));
            // Bollards alternate sides; planters take the opposite rhythm.
            Assert.That(CairoSidewalkGutterPolicy.BollardSide(0), Is.EqualTo(1f));
            Assert.That(CairoSidewalkGutterPolicy.BollardSide(3), Is.EqualTo(-1f));
            Assert.That(CairoSidewalkGutterPolicy.PlanterSide(3),
                Is.Not.EqualTo(CairoSidewalkGutterPolicy.BollardSide(3)));
        }
    }
}
