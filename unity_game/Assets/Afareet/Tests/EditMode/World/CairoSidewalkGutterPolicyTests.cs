using Afareet.World;
using NUnit.Framework;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001 (supersedes U3D-ROAD-002 layout, keeps its separation
    /// intent): flat non-collidable shoulder/rumble 7..9.5 m flush with the
    /// road edge, then behind the 9.5 m guardrail face a recessed gutter,
    /// curb-back slope and raised sidewalk with props whose innermost extent
    /// stays behind the guardrail. Legacy authored road/curb OBJ bounds:
    /// road y .12..195 x +/-7; curb y 0..43 placed at +/-7.28.
    /// </summary>
    public sealed class CairoSidewalkGutterPolicyTests
    {
        [Test]
        public void ContractIsInternallyValid()
        {
            Assert.DoesNotThrow(CairoSidewalkGutterPolicy.ValidateContract);
        }

        [Test]
        public void ShoulderIsFlatFlushRunOffToGuardrailFace()
        {
            Assert.That(CairoSidewalkGutterPolicy.ShoulderInnerOffset,
                Is.EqualTo(CairoSidewalkGutterPolicy.RoadHalfWidth).Within(.001f),
                "Shoulder starts exactly at the drivable road edge.");
            Assert.That(CairoSidewalkGutterPolicy.GuardrailInnerOffset,
                Is.EqualTo(9.5f).Within(.001f));
            Assert.That(CairoSidewalkGutterPolicy.RumbleOuterOffset,
                Is.InRange(CairoSidewalkGutterPolicy.ShoulderInnerOffset,
                    CairoSidewalkGutterPolicy.GuardrailInnerOffset),
                "Rumble/edge band lies inside the shoulder strip.");
            Assert.That(CairoSidewalkGutterPolicy.ShoulderHeight,
                Is.EqualTo(CairoSidewalkGutterPolicy.RoadEdgeHeight).Within(.001f),
                "Shoulder is flush with the road edge: no step, no penalty.");
            Assert.That(CairoSidewalkGutterPolicy.RumbleHeight
                        - CairoSidewalkGutterPolicy.ShoulderHeight,
                Is.InRange(0f, .01f),
                "Rumble band is a readability strip, not a raised step.");

            foreach (var point in CairoSidewalkGutterPolicy.Profile)
                if (point.Offset < CairoSidewalkGutterPolicy.GuardrailInnerOffset)
                    Assert.That(point.Height,
                        Is.EqualTo(CairoSidewalkGutterPolicy.RoadEdgeHeight).Within(.01f),
                        "Nothing raised or recessed inside the shoulder corridor.");
        }

        [Test]
        public void VerticalLevelsStaySeparatedBehindGuardrail()
        {
            Assert.That(CairoSidewalkGutterPolicy.GutterInnerOffset,
                Is.GreaterThanOrEqualTo(CairoSidewalkGutterPolicy.GuardrailInnerOffset),
                "Gutter starts at or behind the guardrail face.");
            Assert.That(CairoSidewalkGutterPolicy.GutterBottomHeight,
                Is.LessThan(CairoSidewalkGutterPolicy.RoadEdgeHeight),
                "Gutter channel must read as recessed below the road edge.");
            Assert.That(CairoSidewalkGutterPolicy.SidewalkInnerOffset,
                Is.GreaterThan(CairoSidewalkGutterPolicy.GuardrailInnerOffset),
                "Sidewalk sits behind the guardrail, not in the shoulder.");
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
        public void ProfileRunsOutwardFromRoadEdgeToGroundSkirt()
        {
            var profile = CairoSidewalkGutterPolicy.Profile;
            for (var i = 1; i < profile.Length; i++)
                Assert.That(profile[i].Offset, Is.GreaterThan(profile[i - 1].Offset),
                    $"Profile point {i} must sit further from the route centre.");

            Assert.That(profile[0].Offset,
                Is.EqualTo(CairoSidewalkGutterPolicy.RoadHalfWidth).Within(.001f),
                "Profile starts at the drivable road edge, not inside it.");
            Assert.That(CairoSidewalkGutterPolicy.SidewalkInnerOffset,
                Is.GreaterThanOrEqualTo(CairoSidewalkGutterPolicy.CurbOuterOffset),
                "Sidewalk starts outside the legacy authored curb.");
            Assert.That(profile[^1].Height, Is.LessThan(0f),
                "Outer skirt must dive below ground so no floating edge shows.");
        }

        [Test]
        public void ForegroundPropsStandBehindGuardrailOnTheSidewalkSlab()
        {
            var guardrail = CairoSidewalkGutterPolicy.GuardrailInnerOffset;
            Assert.That(CairoSidewalkGutterPolicy.BollardOffset
                        - CairoSidewalkGutterPolicy.BollardRadius,
                Is.GreaterThan(guardrail),
                "Bollard innermost extent behind the guardrail.");
            Assert.That(CairoSidewalkGutterPolicy.PlanterOffset
                        - CairoSidewalkGutterPolicy.PlanterHalfWidth,
                Is.GreaterThan(guardrail),
                "Planter innermost extent behind the guardrail.");
            Assert.That(CairoSidewalkGutterPolicy.DrainGrateOffset
                        - CairoSidewalkGutterPolicy.DrainGrateHalfWidth,
                Is.GreaterThan(guardrail),
                "Drain grate innermost extent behind the guardrail.");

            Assert.That(CairoSidewalkGutterPolicy.BollardOffset,
                Is.InRange(CairoSidewalkGutterPolicy.TactileOuterOffset,
                    CairoSidewalkGutterPolicy.SidewalkOuterOffset));
            Assert.That(CairoSidewalkGutterPolicy.PlanterOffset
                        + CairoSidewalkGutterPolicy.PlanterHalfWidth,
                Is.LessThan(CairoSidewalkGutterPolicy.SidewalkOuterOffset));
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
