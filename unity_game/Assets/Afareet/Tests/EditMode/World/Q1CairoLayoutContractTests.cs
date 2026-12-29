using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001 Gate Q1 authored-layout geometry contract.
    ///
    /// Before this gate the densified authored line measured a 5.78 m
    /// tightest centerline radius (DOWNTOWN_CHICANE apex, CP05) and 6.89 m
    /// at NILE_CUT (CP19) with a 49.2° single-joint heading change. Both
    /// radii are below the 9.5 m guardrail inner-face offset of the Q1
    /// common width standard, so the inner guardrail folded across the
    /// centerline into the opposite drivable width. These tests pin the
    /// repaired contract: 14 m drivable / 2.5 m shoulder / guardrail face
    /// at 9.5 m, every corner radius comfortably above that offset, no
    /// hairpin joint, waypoint spacing the checkpoint/AI contracts can
    /// consume, and a start sample that never moves.
    /// </summary>
    public sealed class Q1CairoLayoutContractTests
    {
        [Test]
        public void Q1WidthConstantsMatchCommonStandard()
        {
            Assert.That(CairoVerticalSliceLayout.Q1DrivableWidthMeters,
                Is.EqualTo(14f).Within(.001f), "Drivable asphalt is 14 m wide.");
            Assert.That(CairoVerticalSliceLayout.Q1DrivableHalfWidthMeters,
                Is.EqualTo(7f).Within(.001f));
            Assert.That(CairoVerticalSliceLayout.Q1ShoulderWidthMeters,
                Is.EqualTo(2.5f).Within(.001f),
                "Non-collidable shoulder is 2.5 m each side.");
            Assert.That(CairoVerticalSliceLayout.Q1GuardrailInnerFaceLateralMeters,
                Is.EqualTo(9.5f).Within(.001f),
                "Guardrail inner face sits at |lateral| = 9.5 m.");
            Assert.That(CairoVerticalSliceLayout.Q1DrivableWidthMeters,
                Is.GreaterThanOrEqualTo(CairoVerticalSliceLayout.Q1MinimumCornerWidthMeters),
                "Full drivable width clears the 12 m corner floor (NFS §2).");

            // The corner-radius policy only makes sense relative to the width
            // standard: at the target radius the inner drivable edge and the
            // inner guardrail still describe real, positive-radius arcs
            // instead of folding across the centerline.
            Assert.That(
                CairoVerticalSliceLayout.Q1TargetMinimumCornerRadiusMeters
                - CairoVerticalSliceLayout.Q1DrivableHalfWidthMeters,
                Is.GreaterThanOrEqualTo(8f).Within(.001f),
                "Inner drivable-edge radius at the tightest allowed corner.");
            Assert.That(
                CairoVerticalSliceLayout.Q1TargetMinimumCornerRadiusMeters
                - CairoVerticalSliceLayout.Q1GuardrailInnerFaceLateralMeters,
                Is.GreaterThanOrEqualTo(5.5f).Within(.001f),
                "Inner guardrail radius at the tightest allowed corner.");
            Assert.That(CairoVerticalSliceLayout.Q1MinimumCornerRadiusFloorMeters,
                Is.GreaterThan(CairoVerticalSliceLayout.Q1GuardrailInnerFaceLateralMeters),
                "Even the fail-closed floor stays above the guardrail offset.");
        }

        [Test]
        public void AuthoredLayoutMeetsQ1CornerPolicy()
        {
            Assert.That(
                CairoVerticalSliceLayout.TryLoadSampledPositions(
                    CairoVerticalSliceLayout.RuntimeSegmentCount,
                    out var positions, out var reason),
                Is.True, $"Authored layout must load and pass Q1 geometry: {reason}");
            Assert.That(positions.Length,
                Is.EqualTo(CairoVerticalSliceLayout.RuntimeSegmentCount),
                "Checkpoint/AI contract: exactly 72 ordered samples.");

            CairoVerticalSliceLayout.MeasureCornerGeometry(positions,
                out var minRadius, out var minRadiusIndex,
                out var maxHeadingDelta, out var minSpacing);

            Assert.That(minRadius,
                Is.GreaterThanOrEqualTo(
                    CairoVerticalSliceLayout.Q1MinimumCornerRadiusFloorMeters),
                $"Tightest corner radius {minRadius:F2} m at sample {minRadiusIndex} " +
                "must stay above the Q1 floor (was 5.78 m before Gate Q1).");
            Assert.That(minRadius,
                Is.GreaterThan(CairoVerticalSliceLayout.Q1GuardrailInnerFaceLateralMeters),
                "Inner guardrail must not fold across the centerline.");
            Assert.That(maxHeadingDelta,
                Is.LessThanOrEqualTo(CairoVerticalSliceLayout.Q1MaximumHeadingDeltaDegrees),
                $"No hairpin joint (was 49.2 degrees before Gate Q1): {maxHeadingDelta:F1}.");
            Assert.That(minSpacing,
                Is.GreaterThanOrEqualTo(CairoVerticalSliceLayout.Q1MinimumWaypointSpacingMeters),
                $"Waypoint spacing stays consumable by checkpoints/AI: {minSpacing:F2} m.");
        }

        [Test]
        public void StartSampleIsPinnedAndSamplingIsDeterministic()
        {
            Assert.That(
                CairoVerticalSliceLayout.TryLoadSampledPositions(
                    CairoVerticalSliceLayout.RuntimeSegmentCount,
                    out var first, out var reason),
                Is.True, reason);
            Assert.That(
                CairoVerticalSliceLayout.TryLoadSampledPositions(
                    CairoVerticalSliceLayout.RuntimeSegmentCount,
                    out var second, out reason),
                Is.True, reason);

            // CP00_START in the authored document: start grid, finish gate and
            // checkpoint 0 all derive from sample 0, so corner relaxation must
            // never move it.
            Assert.That(first[0].x, Is.EqualTo(76f).Within(.001f));
            Assert.That(first[0].z, Is.EqualTo(-2f).Within(.001f));

            for (var i = 0; i < first.Length; i++)
                Assert.That(Vector3.Distance(first[i], second[i]),
                    Is.EqualTo(0f).Within(.0001f),
                    $"Sampling must be deterministic (sample {i}).");
        }

        [Test]
        public void RelaxationRepairsSyntheticSubGuardrailCorner()
        {
            // 72-gon on a 60 m circle with one sample pulled 12 m inward:
            // a ~7 m joint radius, i.e. inside the guardrail offset, like
            // the pre-Q1 chicane apex.
            var positions = new Vector3[CairoVerticalSliceLayout.RuntimeSegmentCount];
            for (var i = 0; i < positions.Length; i++)
            {
                var angle = i / (float)positions.Length * Mathf.PI * 2f;
                positions[i] = new Vector3(Mathf.Cos(angle) * 60f, 0f, Mathf.Sin(angle) * 60f);
            }
            positions[36] *= 48f / 60f;

            CairoVerticalSliceLayout.MeasureCornerGeometry(positions,
                out var rawMinRadius, out _, out _, out _);
            Assert.That(rawMinRadius,
                Is.LessThan(CairoVerticalSliceLayout.Q1GuardrailInnerFaceLateralMeters),
                $"Synthetic corner must start sub-standard: {rawMinRadius:F2} m.");

            var relaxed = CairoVerticalSliceLayout.RelaxCornersForQ1(positions);

            Assert.That(relaxed.Length, Is.EqualTo(positions.Length),
                "Relaxation preserves sample count/order.");
            Assert.That(Vector3.Distance(relaxed[0], positions[0]),
                Is.EqualTo(0f).Within(.0001f), "Sample 0 is pinned.");
            CairoVerticalSliceLayout.MeasureCornerGeometry(relaxed,
                out var relaxedMinRadius, out _, out var maxHeadingDelta, out _);
            Assert.That(relaxedMinRadius,
                Is.GreaterThanOrEqualTo(
                    CairoVerticalSliceLayout.Q1MinimumCornerRadiusFloorMeters),
                $"Relaxed corner must meet the Q1 floor: {relaxedMinRadius:F2} m.");
            Assert.That(maxHeadingDelta,
                Is.LessThanOrEqualTo(CairoVerticalSliceLayout.Q1MaximumHeadingDeltaDegrees));
        }

        [Test]
        public void ValidationFailsClosedWhenAuthoredCornerNeedsRedesign()
        {
            // Structurally valid document (24 points, 6+ sectors, extents and
            // length above the legacy floors) whose authored line dives
            // through the middle of the loop. Repairing it would move samples
            // far beyond the relaxation deviation bound, so validation must
            // reject it for re-authoring instead of silently redesigning the
            // track or shipping a hairpin.
            var points = new CairoVerticalSliceLayout.ControlPoint[
                CairoVerticalSliceLayout.RequiredControlPoints];
            for (var i = 0; i < points.Length; i++)
            {
                var angle = i / (float)points.Length * Mathf.PI * 2f;
                points[i] = new CairoVerticalSliceLayout.ControlPoint
                {
                    id = $"CP{i:00}",
                    sector = $"SECTOR_{i / 4}",
                    position = new Vector3(
                        Mathf.Cos(angle) * 95f, 0f, Mathf.Sin(angle) * 55f),
                };
            }
            points[6].position = Vector3.zero;

            var document = new CairoVerticalSliceLayout.Document
            {
                schemaVersion = 1,
                layoutId = CairoVerticalSliceLayout.LayoutId,
                authoringState = "AUTHORED_LAYOUT",
                closedLoop = true,
                samplesPerControlPoint = CairoVerticalSliceLayout.SamplesPerControlPoint,
                points = points,
            };

            Assert.That(
                CairoVerticalSliceLayout.ValidateDocument(
                    document, CairoVerticalSliceLayout.RuntimeSegmentCount, out var reason),
                Is.False, "A corner needing redesign must fail closed.");
            Assert.That(reason, Does.StartWith("q1-"),
                $"Rejection must name the Q1 geometry gate, got: {reason}");
        }
    }
}
