using System;
using System.Collections.Generic;
using Afareet.Race;
using Afareet.Race.AI;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    /// <summary>
    /// Q2 AI racing-line contract (NFS brief §7/§13, core only): apex
    /// lines instead of centre trains on the Q1 track (14 m asphalt,
    /// 2.5 m shoulder, guardrail face 9.5 m; Ring Road 18/11.5 m),
    /// spacing-independent line/speeds, capped personality/blocking/
    /// nitro, and same-physics planning budgets. Static/EditMode
    /// evidence only -- gate PASS still needs owner-judged real-device
    /// video; nothing here claims Q1 or Q2 passed.
    /// </summary>
    public sealed class Q2AiLineContractTests
    {
        // Rectangular loop, all right turns, corner at (0, 90).
        private static List<AiVec2> Rectangle(float spacing)
        {
            var points = new List<AiVec2>();
            for (var z = 0f; z <= 90f; z += spacing) points.Add(new AiVec2(0f, z));
            for (var x = spacing; x <= 90f; x += spacing) points.Add(new AiVec2(x, 90f));
            for (var z = 90f - spacing; z >= 0f; z -= spacing) points.Add(new AiVec2(90f, z));
            for (var x = 90f - spacing; x >= spacing; x -= spacing) points.Add(new AiVec2(x, 0f));
            return points;
        }

        private static int CornerIndex(List<AiVec2> points)
        {
            var best = 0;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < points.Count; i++)
            {
                var dx = points[i].X;
                var dz = points[i].Z - 90f;
                var distance = dx * dx + dz * dz;
                if (distance < bestDistance) { bestDistance = distance; best = i; }
            }
            return best;
        }

        [Test]
        public void Q1WidthsKeepLineOnAsphaltNeverShoulderOrGuardrail()
        {
            Assert.That(RacingLineBuilder.Q1GuardrailInnerFaceMeters,
                Is.EqualTo(9.5f).Within(0.001f));
            var hero = RacingLineBuilder.Build(Rectangle(15f), 7f, 1f);
            Assert.That(hero.UsableHalfWidthMeters, Is.EqualTo(5.4f).Within(0.01f));
            var ring = RacingLineBuilder.Build(Rectangle(15f), 9f, 1f);
            Assert.That(ring.UsableHalfWidthMeters, Is.EqualTo(7.4f).Within(0.01f));
            // Caller passing the guardrail offset by mistake is capped
            // to the widest Q1 asphalt, never planned onto the shoulder.
            var mistaken = RacingLineBuilder.Build(Rectangle(15f), 11.5f, 1f);
            Assert.That(mistaken.UsableHalfWidthMeters, Is.EqualTo(7.4f).Within(0.01f));
            for (var i = 0; i < hero.Count; i++)
                Assert.That(Math.Abs(hero.OffsetAt(i)),
                    Is.LessThanOrEqualTo(hero.UsableHalfWidthMeters + 0.001f));
            // Overtake displacement cannot aim through the rail either.
            var sample = hero.SampleAt(0);
            var aim = hero.AimPoint(0, 100f);
            var lateral = AiVec2.Dot(aim - sample.Position, sample.Right);
            Assert.That(Math.Abs(lateral),
                Is.LessThanOrEqualTo(hero.UsableHalfWidthMeters + 0.001f));
        }

        [Test]
        public void ApexLineIsOutsideInsideOutsideNotCentreTrain()
        {
            var points = Rectangle(15f);
            var corner = CornerIndex(points);
            var line = RacingLineBuilder.Build(points, 7f, 1f);
            Assert.That(line.OffsetAt(corner - 3), Is.LessThan(-1.5f)); // entry outside
            Assert.That(line.OffsetAt(corner), Is.GreaterThan(2.5f));    // apex inside
            Assert.That(line.OffsetAt(corner + 3), Is.LessThan(-1.5f));  // exit outside
        }

        [Test]
        public void LineAndApexSpeedAreWaypointSpacingIndependent()
        {
            var apexSpeeds = new List<float>();
            foreach (var spacing in new[] { 5f, 10f, 15f })
            {
                var points = Rectangle(spacing);
                var corner = CornerIndex(points);
                var line = RacingLineBuilder.Build(points, 7f, 1f);
                Assert.That(line.OffsetAt(corner), Is.InRange(2.5f, 5.4f),
                    $"apex offset at {spacing} m spacing");
                apexSpeeds.Add(line.TargetSpeedKphAt(corner));
            }
            Assert.That(Math.Max(apexSpeeds[0], Math.Max(apexSpeeds[1], apexSpeeds[2])) -
                        Math.Min(apexSpeeds[0], Math.Min(apexSpeeds[1], apexSpeeds[2])),
                Is.LessThan(15f));
        }

        [Test]
        public void OffsetSlopeIsFollowableAtDenseSpacing()
        {
            var points = Rectangle(5f);
            var line = RacingLineBuilder.Build(points, 7f, 1f);
            for (var i = 0; i < line.Count; i++)
            {
                var next = (i + 1) % line.Count;
                var segment = (points[next] - points[i]).Length;
                var slope = Math.Abs(line.OffsetAt(next) - line.OffsetAt(i)) /
                            Math.Max(0.01f, segment);
                Assert.That(slope, Is.LessThanOrEqualTo(
                    RacingLineBuilder.MaxLateralSlopeMetersPerMeter + 0.01f));
            }
        }

        [Test]
        public void DuplicateWaypointKeepsIndexContractAndCorner()
        {
            var points = Rectangle(15f);
            var corner = CornerIndex(points);
            points.Insert(corner, points[corner]); // duplicated apex sample
            var line = RacingLineBuilder.Build(points, 7f, 1f);
            Assert.That(line.Count, Is.EqualTo(points.Count));
            // The corner must not vanish (full-speed target) or spike.
            Assert.That(line.TargetSpeedKphAt(corner), Is.LessThan(90f));
            Assert.That(line.OffsetAt(corner), Is.GreaterThan(1f));
        }

        [Test]
        public void SpeedCapsKeepRivalInsidePlayerPhysics()
        {
            var line = RacingLineBuilder.Build(
                Rectangle(15f), 7f, 1f, cornerSpeedBias: 3f,
                maxTargetSpeedKph: 300f);
            for (var i = 0; i < line.Count; i++)
                Assert.That(line.TargetSpeedKphAt(i),
                    Is.LessThanOrEqualTo(RacingLineBuilder.MaxTargetSpeedCapKph));
            // Shared planning budgets: builder and legacy planner agree.
            Assert.That(RacingLineBuilder.LateralAccelMetersPerSecond2,
                Is.EqualTo(CornerSpeedPolicy.LateralAccelMetersPerSecond2));
            Assert.That(RacingLineBuilder.BrakingDecelMetersPerSecond2,
                Is.EqualTo(CornerSpeedPolicy.BrakingDecelMetersPerSecond2));
        }

        [Test]
        public void PersonalityChangesLineUsage()
        {
            var points = Rectangle(15f);
            var corner = CornerIndex(points);
            var stage = StageAiProfile.ForStageId(StageAiProfile.CairoNightId);
            var clean = RacingLineBuilder.BuildFor(points, stage,
                AiPersonality.For(AiArchetype.Clean));
            var lateBraker = RacingLineBuilder.BuildFor(points, stage,
                AiPersonality.For(AiArchetype.LateBraker));
            Assert.That(Math.Abs(lateBraker.OffsetAt(corner)),
                Is.GreaterThan(Math.Abs(clean.OffsetAt(corner))));
        }

        [Test]
        public void CornerSpeedIsRadiusAwareAndSanitised()
        {
            // Q1 minimum centreline radius 15 m at the shared budget.
            Assert.That(CornerSpeedPolicy.TargetSpeedKphForRadius(15f, 125f),
                Is.EqualTo(46f).Within(2f));
            Assert.That(CornerSpeedPolicy.TargetSpeedKphForRadius(
                float.PositiveInfinity, 125f), Is.EqualTo(125f).Within(0.01f));
            Assert.That(CornerSpeedPolicy.BrakingAllowanceKph(50f, 60f),
                Is.GreaterThan(CornerSpeedPolicy.BrakingAllowanceKph(50f, 10f)));
            var nanPlan = CornerSpeedPolicy.Plan(float.NaN, float.NaN);
            Assert.That(nanPlan.Severity01, Is.EqualTo(1f));
            Assert.That(nanPlan.Brake01, Is.EqualTo(0f));
            Assert.That(float.IsNaN(nanPlan.TargetSpeedKph), Is.False);
        }

        [Test]
        public void LookaheadBrakesForRadiusBeforeCorner()
        {
            var created = new List<GameObject>();
            try
            {
                Transform Point(float x, float z)
                {
                    var obj = new GameObject("W");
                    obj.transform.position = new Vector3(x, 0f, z);
                    created.Add(obj);
                    return obj.transform;
                }
                var path = new List<Transform>
                {
                    Point(0f, 0f), Point(0f, 10f), Point(10f, 10f),
                    Point(20f, 10f), Point(30f, 10f)
                };
                var plan = RacingLineLookahead.Plan(path, 1, 120f, 2);
                Assert.That(plan.SpeedPlan.TargetSpeedKph, Is.LessThan(65f));
                Assert.That(plan.SpeedPlan.Brake01, Is.GreaterThan(0f));
                Assert.That(plan.UseNitro, Is.False);
            }
            finally
            {
                foreach (var obj in created) UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        private static AiPerception Perception(
            float ownLateral = 0f, float rivalGap = float.PositiveInfinity,
            float trafficGap = float.PositiveInfinity, float trafficLateral = 0f,
            float behindGap = float.PositiveInfinity, float behindLateral = 0f,
            float leftClearance = 1f, float rightClearance = 1f,
            float usable = 5.4f)
        {
            return new AiPerception(
                100f, ownLateral, 0.5f, usable,
                rivalGap, 0f, 80f,
                trafficGap, trafficLateral, 40f,
                behindGap, behindLateral,
                leftClearance, rightClearance, 0f);
        }

        [Test]
        public void DecisionCapsUsableWidthBlockAndNitro()
        {
            var club = AiDifficulty.For(AiDifficultyTier.Club);
            Assert.That(Perception(usable: 11.5f).UsableHalfWidthMeters,
                Is.EqualTo(AiDecisionPolicy.MaxUsableHalfWidthMeters).Within(0.01f));

            // Block is one capped covering move, not a full-road swerve.
            var block = AiDecisionPolicy.Decide(
                Perception(ownLateral: -4f, behindGap: 8f, behindLateral: 5f),
                AiPersonality.For(AiArchetype.Defensive), club);
            Assert.That(block.Manoeuvre, Is.EqualTo(AiManoeuvre.Block));
            Assert.That(block.TargetLateralMeters,
                Is.LessThanOrEqualTo(-4f + AiDecisionPolicy.MaxBlockDisplacementMeters + 0.01f));
            // Attacker already alongside: no block into contact.
            var alongside = AiDecisionPolicy.Decide(
                Perception(behindGap: 2f, behindLateral: 2.5f),
                AiPersonality.For(AiArchetype.Defensive), club);
            Assert.That(alongside.Manoeuvre, Is.Not.EqualTo(AiManoeuvre.Block));

            // Boxed-in traffic: hold our lateral, never steer at traffic.
            var boxed = AiDecisionPolicy.Decide(
                Perception(ownLateral: 2f, trafficGap: 5f, trafficLateral: -2f,
                    leftClearance: 0f, rightClearance: 0f),
                AiPersonality.For(AiArchetype.Clean), club);
            Assert.That(boxed.Manoeuvre, Is.EqualTo(AiManoeuvre.AvoidTraffic));
            Assert.That(boxed.TargetLateralMeters, Is.EqualTo(2f).Within(0.01f));

            // Overtake nitro needs a clear gap to the car being passed.
            var closePass = AiDecisionPolicy.Decide(
                Perception(rivalGap: 5f),
                AiPersonality.For(AiArchetype.Aggressive), club);
            Assert.That(closePass.NitroAllowed, Is.False);
        }
    }
}
