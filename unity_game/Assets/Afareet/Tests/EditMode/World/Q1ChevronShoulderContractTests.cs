using Afareet.World;
using NUnit.Framework;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001 common corridor contract for the chevron + sidewalk/
    /// gutter/shoulder slice (Programmer 11): drivable half-width 7 m, flat
    /// shoulder/rumble 7..9.5 m, guardrail inner face 9.5 m, and every
    /// bollard, planter, drain grate, sidewalk edge and chevron board/post
    /// innermost extent behind 9.5 m. Chevrons sit before the corner facing
    /// the approach. Collider absence is structural (neither pass adds a
    /// collider; primitive colliders are destroyed immediately) and is
    /// covered by source review, not assertable from policy constants.
    /// </summary>
    public sealed class Q1ChevronShoulderContractTests
    {
        private const float Guardrail = 9.5f;

        [Test]
        public void CorridorConstantsAgreeAcrossBothPasses()
        {
            Assert.That(CairoSidewalkGutterPolicy.RoadHalfWidth, Is.EqualTo(7f).Within(.001f));
            Assert.That(CornerChevronPolicy.RoadHalfWidth, Is.EqualTo(7f).Within(.001f));
            Assert.That(CairoSidewalkGutterPolicy.GuardrailInnerOffset,
                Is.EqualTo(Guardrail).Within(.001f));
            Assert.That(CornerChevronPolicy.GuardrailInnerOffset,
                Is.EqualTo(Guardrail).Within(.001f));
            Assert.DoesNotThrow(CairoSidewalkGutterPolicy.ValidateContract);
            Assert.DoesNotThrow(CornerChevronPolicy.ValidateContract);
        }

        [Test]
        public void ChevronBoardsAndPostsStayBehindGuardrail()
        {
            Assert.That(CornerChevronPolicy.BoardInnerExtent, Is.GreaterThan(Guardrail),
                "Board innermost edge behind the guardrail face.");
            Assert.That(CornerChevronPolicy.PostInnerExtent, Is.GreaterThan(Guardrail),
                "Post innermost edge behind the guardrail face.");
            Assert.That(CornerChevronPolicy.BoardCenterHeight
                        - CornerChevronPolicy.BoardHeight * .5f,
                Is.GreaterThan(0f), "Board clears the ground on its post.");
        }

        [Test]
        public void ChevronsReadBeforeTheTurnAndPointIntoIt()
        {
            for (var i = 0; i < CornerChevronPolicy.BoardCount; i++)
            {
                var distanceBeforeCorner = CornerChevronPolicy.ApproachLead
                    - CornerChevronPolicy.BoardLongitudinalOffset(i);
                Assert.That(distanceBeforeCorner, Is.GreaterThan(0f),
                    $"Board {i} must sit before the corner waypoint.");
            }

            Assert.That(CornerChevronPolicy.ApproachLead,
                Is.GreaterThanOrEqualTo(10f),
                "Centre board far enough ahead to read before braking/turn-in.");
            // Outside board: arrow points back toward the route centre,
            // i.e. in the direction the road turns.
            Assert.That(CornerChevronPolicy.ArrowDirection(1f), Is.EqualTo(-1f));
            Assert.That(CornerChevronPolicy.ArrowDirection(-1f), Is.EqualTo(1f));
        }

        [Test]
        public void NothingRaisedOrStandingInsideShoulderCorridor()
        {
            foreach (var point in CairoSidewalkGutterPolicy.Profile)
                if (point.Offset < Guardrail)
                    Assert.That(point.Height,
                        Is.EqualTo(CairoSidewalkGutterPolicy.RoadEdgeHeight).Within(.01f),
                        "Shoulder/rumble profile is flat run-off, no step.");

            Assert.That(CairoSidewalkGutterPolicy.SidewalkInnerOffset,
                Is.GreaterThan(Guardrail));
            Assert.That(CairoSidewalkGutterPolicy.BollardOffset
                        - CairoSidewalkGutterPolicy.BollardRadius,
                Is.GreaterThan(Guardrail));
            Assert.That(CairoSidewalkGutterPolicy.PlanterOffset
                        - CairoSidewalkGutterPolicy.PlanterHalfWidth,
                Is.GreaterThan(Guardrail));
            Assert.That(CairoSidewalkGutterPolicy.DrainGrateOffset
                        - CairoSidewalkGutterPolicy.DrainGrateHalfWidth,
                Is.GreaterThan(Guardrail));
        }
    }
}
