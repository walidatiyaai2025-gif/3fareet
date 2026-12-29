using System;
using System.Collections.Generic;
using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class RacingLineBuilderTests
    {
        // Rectangular loop, 15 m sample spacing, 90 m straights.
        // Corners (all right turns) at indices 0, 6, 12, 18.
        private static List<AiVec2> Rectangle()
        {
            var points = new List<AiVec2>();
            for (var z = 0; z <= 90; z += 15) points.Add(new AiVec2(0f, z));       // 0..6 north
            for (var x = 15; x <= 90; x += 15) points.Add(new AiVec2(x, 90f));    // 7..12 east
            for (var z = 75; z >= 0; z -= 15) points.Add(new AiVec2(90f, z));     // 13..18 south
            for (var x = 75; x >= 15; x -= 15) points.Add(new AiVec2(x, 0f));     // 19..23 west
            return points;
        }

        [Test]
        public void RightTurnLineIsOutsideInsideOutside()
        {
            var line = RacingLineBuilder.Build(Rectangle(), 7f, 1f);
            // Entry (index 3, mid-straight before the corner at 6): line
            // sits LEFT (outside of the upcoming right turn).
            Assert.That(line.OffsetAt(3), Is.LessThan(-0.5f));
            // Apex (index 6): line cuts to the RIGHT (inside).
            Assert.That(line.OffsetAt(6), Is.GreaterThan(0.5f));
            // Exit (index 9): released back outside (left of travel,
            // which is now eastward so outside is north/negative lateral).
            Assert.That(line.OffsetAt(9), Is.LessThan(-0.5f));
        }

        [Test]
        public void OffsetsNeverExceedUsableHalfWidth()
        {
            var line = RacingLineBuilder.Build(Rectangle(), 7f, 1f);
            Assert.That(line.UsableHalfWidthMeters, Is.EqualTo(5.4f).Within(0.01f));
            for (var i = 0; i < line.Count; i++)
                Assert.That(Math.Abs(line.OffsetAt(i)),
                    Is.LessThanOrEqualTo(line.UsableHalfWidthMeters + 0.001f));
        }

        [Test]
        public void NarrowerStageAndLowerLineUsageUseLessRoad()
        {
            var wide = RacingLineBuilder.Build(Rectangle(), 9f, 1f);
            var narrow = RacingLineBuilder.Build(Rectangle(), 7f, 0.6f);
            Assert.That(Math.Abs(narrow.OffsetAt(6)),
                Is.LessThan(Math.Abs(wide.OffsetAt(6))));
        }

        [Test]
        public void CornerTargetSpeedIsSlowerThanStraightWithBrakingZone()
        {
            var line = RacingLineBuilder.Build(Rectangle(), 7f, 1f);
            var apex = line.TargetSpeedKphAt(6);
            var brakingZone = line.TargetSpeedKphAt(4);
            var straight = line.TargetSpeedKphAt(3);
            Assert.That(apex, Is.InRange(40f, 90f));
            // Two samples before the corner the car must already be
            // shedding speed, but is still faster than at the apex.
            Assert.That(brakingZone, Is.GreaterThan(apex));
            Assert.That(brakingZone, Is.LessThan(RacingLineBuilder.DefaultMaxTargetSpeedKph));
            Assert.That(straight, Is.GreaterThanOrEqualTo(brakingZone));
        }

        [Test]
        public void ConstantRadiusCircleHasUniformLineAndSpeed()
        {
            var points = new List<AiVec2>();
            const float radius = 100f;
            for (var i = 0; i < 36; i++)
            {
                var angle = i / 36f * Math.PI * 2.0;
                points.Add(new AiVec2(
                    (float)(Math.Sin(angle) * radius),
                    (float)(Math.Cos(angle) * radius)));
            }
            var line = RacingLineBuilder.Build(points, 7f, 0.9f);
            var firstOffset = line.OffsetAt(0);
            var firstSpeed = line.TargetSpeedKphAt(0);
            for (var i = 1; i < line.Count; i++)
            {
                Assert.That(line.OffsetAt(i), Is.EqualTo(firstOffset).Within(0.35f));
                Assert.That(line.TargetSpeedKphAt(i), Is.EqualTo(firstSpeed).Within(6f));
            }
            Assert.That(line.TotalLengthMeters, Is.InRange(600f, 640f));
        }

        [Test]
        public void StageProfilesBuildDifferentLinesPerStage()
        {
            var personality = AiPersonality.For(AiArchetype.Clean);
            var downtown = RacingLineBuilder.BuildFor(Rectangle(),
                StageAiProfile.ForStageId(StageAiProfile.DowntownId), personality);
            var ringRoad = RacingLineBuilder.BuildFor(Rectangle(),
                StageAiProfile.ForStageId(StageAiProfile.RingRoadId), personality);
            // Ring Road is wider and faster: bigger offsets, higher speeds.
            Assert.That(ringRoad.UsableHalfWidthMeters,
                Is.GreaterThan(downtown.UsableHalfWidthMeters));
            Assert.That(ringRoad.TargetSpeedKphAt(6),
                Is.GreaterThan(downtown.TargetSpeedKphAt(6)));
        }

        [Test]
        public void InvalidCenterlinesThrow()
        {
            Assert.Throws<ArgumentNullException>(
                () => RacingLineBuilder.Build(null, 7f, 1f));
            Assert.Throws<ArgumentException>(
                () => RacingLineBuilder.Build(
                    new List<AiVec2> { new AiVec2(0, 0), new AiVec2(0, 10) }, 7f, 1f));
            Assert.Throws<ArgumentException>(
                () => RacingLineBuilder.Build(new List<AiVec2>
                {
                    new AiVec2(0, 0), new AiVec2(0, 10),
                    new AiVec2(float.NaN, 20), new AiVec2(10, 20)
                }, 7f, 1f));
        }

        [Test]
        public void IndexAtDistanceWrapsAroundLoop()
        {
            var line = RacingLineBuilder.Build(Rectangle(), 7f, 1f);
            Assert.That(line.IndexAtDistance(0f), Is.EqualTo(0));
            Assert.That(line.IndexAtDistance(line.TotalLengthMeters + 1f),
                Is.EqualTo(line.IndexAtDistance(1f)));
            Assert.That(line.IndexAtDistance(-1f),
                Is.InRange(0, line.Count - 1));
        }
    }
}
