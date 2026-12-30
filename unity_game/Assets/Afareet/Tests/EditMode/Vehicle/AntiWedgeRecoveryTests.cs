using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle
{
    public sealed class AntiWedgeRecoveryTests
    {
        [Test]
        public void IsWedged_RequiresPinnedSpeedThrottleAndOpposingContact()
        {
            // Pinned nose-in, full throttle, normal opposing drive direction.
            Assert.That(AntiWedgePolicy.IsWedged(0.2f, 0.92f, true, -1f), Is.True);
            // Moving: not wedged.
            Assert.That(AntiWedgePolicy.IsWedged(5f, 0.92f, true, -1f), Is.False);
            // No drive intent: parked against a wall is not a wedge.
            Assert.That(AntiWedgePolicy.IsWedged(0.2f, 0.1f, true, -1f), Is.False);
            // No fresh contact.
            Assert.That(AntiWedgePolicy.IsWedged(0.2f, 0.92f, false, -1f), Is.False);
            // Wall beside/behind, not opposing.
            Assert.That(AntiWedgePolicy.IsWedged(0.2f, 0.92f, true, -0.1f), Is.False);
            // Reversing into a wall behind also wedges.
            Assert.That(AntiWedgePolicy.IsWedged(0.2f, -0.9f, true, -0.9f), Is.True);
        }

        [Test]
        public void WedgeEscalation_NudgeFirst_RespawnAtOnePointEight()
        {
            Assert.That(AntiWedgePolicy.Evaluate(0.2f, 10f),
                Is.EqualTo(AntiWedgePolicy.WedgeAction.None));
            Assert.That(AntiWedgePolicy.Evaluate(
                    AntiWedgePolicy.NudgeAfterWedgeSeconds, 10f),
                Is.EqualTo(AntiWedgePolicy.WedgeAction.Nudge));
            // Nudge cooldown prevents it becoming a thruster.
            Assert.That(AntiWedgePolicy.Evaluate(1f, 0.1f),
                Is.EqualTo(AntiWedgePolicy.WedgeAction.None));
            Assert.That(AntiWedgePolicy.Evaluate(
                    AntiWedgePolicy.RespawnAfterWedgeSeconds, 0f),
                Is.EqualTo(AntiWedgePolicy.WedgeAction.Respawn));
            Assert.That(AntiWedgePolicy.RespawnAfterWedgeSeconds,
                Is.EqualTo(1.8f).Within(.0001f));

            // Timer decays (never hard-resets) when free: a brief creep /
            // contact flicker cannot erase a wedge, but ~1s free clears it.
            var timer = AntiWedgePolicy.AdvanceWedgeTimer(0f, true, 1f);
            Assert.That(AntiWedgePolicy.AdvanceWedgeTimer(timer, false, 0.1f),
                Is.EqualTo(0.8f).Within(.0001f));
            Assert.That(AntiWedgePolicy.AdvanceWedgeTimer(timer, false, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void ComputeNudge_PushesOutAndYawsNoseTowardEscape()
        {
            // Wall ahead: normal (0,-1), forward +Z, steer right.
            var nudge = AntiWedgePolicy.ComputeNudge(0f, -1f, 0f, 1f, 1f);
            Assert.That(nudge.VelocityZ, Is.LessThan(0f)); // pushback away from wall
            Assert.That(nudge.VelocityX, Is.GreaterThan(0f)); // escape to the right
            Assert.That(nudge.YawDegrees, Is.GreaterThan(0f)); // nose turns right

            var left = AntiWedgePolicy.ComputeNudge(0f, -1f, 0f, 1f, -1f);
            Assert.That(left.VelocityX, Is.LessThan(0f));
            Assert.That(left.YawDegrees, Is.LessThan(0f));

            // Degenerate normal: no nudge, no NaN.
            var none = AntiWedgePolicy.ComputeNudge(0f, 0f, 0f, 1f, 1f);
            Assert.That(none.VelocityX, Is.EqualTo(0f));
            Assert.That(none.YawDegrees, Is.EqualTo(0f));
        }

        [Test]
        public void EvaluateRespawn_CoversStuckWedgeFlipVoidFallOffRoad()
        {
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(0f, 0f, 0f, 0f, 0f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.None));
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(
                    VehicleRecoveryPolicy.StuckSecondsBeforeAutoRecovery, 0f, 0f, 0f, 0f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Stuck));
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(0f, 2.5f, 0f, 0f, 0f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Wedged));
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(
                    0f, 0f, VehicleRecoveryPolicy.FlippedSecondsBeforeRecovery, 0f, 0f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Flipped));
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(
                    0f, 0f, 0f, VehicleRecoveryPolicy.FallingSecondsBeforeRecovery, 0f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Falling));
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(
                    0f, 0f, 0f, 0f, VehicleRecoveryPolicy.OffRoadSecondsBeforeRecovery, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.OffRoadBogged));
            // Void is immediate and wins over everything.
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(0f, 0f, 0f, 0f, 0f, true),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Void));
            Assert.That(VehicleRecoveryPolicy.StuckSecondsBeforeAutoRecovery,
                Is.EqualTo(2.0f).Within(.0001f));
            // Tilted/perched with no registered contact also auto-recovers.
            Assert.That(VehicleRecoveryPolicy.EvaluateRespawn(
                    0f, 0f, 0f, 0f, 0f, false,
                    VehicleRecoveryPolicy.TiltedSecondsBeforeRecovery),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnTrigger.Tilted));
        }

        [Test]
        public void RecoveryConditions_FlipVoidFallOffRoadClassification()
        {
            Assert.That(VehicleRecoveryPolicy.IsFlipped(1f), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsFlipped(0f), Is.True);
            Assert.That(VehicleRecoveryPolicy.IsFlipped(-1f), Is.True);

            Assert.That(VehicleRecoveryPolicy.IsInVoid(0f), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsInVoid(
                -VehicleRecoveryPolicy.VoidDropMeters - 1f), Is.True);

            Assert.That(VehicleRecoveryPolicy.IsFalling(-20f, false), Is.True);
            Assert.That(VehicleRecoveryPolicy.IsFalling(-20f, true), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsFalling(-2f, false), Is.False);

            // Sidewalk: bogged-slow counts, fast shortcut does not.
            Assert.That(VehicleRecoveryPolicy.IsOffRoadBogged(true, true, 2f), Is.True);
            Assert.That(VehicleRecoveryPolicy.IsOffRoadBogged(true, true, 20f), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsOffRoadBogged(false, true, 2f), Is.False);
            Assert.That(VehicleRecoveryPolicy.IsOffRoadBogged(true, false, 2f), Is.False);
        }

        [Test]
        public void SelectRespawnSource_NearestAllowedTrackPointElseCheckpointElseSpawn()
        {
            // Nearest legal track point closer than checkpoint: use it.
            Assert.That(VehicleRecoveryPolicy.SelectRespawnSource(true, 40f, true, 10f, true),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnSource.NearestTrackPoint));
            // Candidate outside the ordered-advance window: never a shortcut.
            Assert.That(VehicleRecoveryPolicy.SelectRespawnSource(true, 40f, true, 10f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnSource.LastCheckpoint));
            // Checkpoint closer than candidate: checkpoint wins.
            Assert.That(VehicleRecoveryPolicy.SelectRespawnSource(true, 5f, true, 10f, true),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnSource.LastCheckpoint));
            // No checkpoint yet but a legal candidate exists.
            Assert.That(VehicleRecoveryPolicy.SelectRespawnSource(false, -1f, true, 10f, true),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnSource.NearestTrackPoint));
            // Nothing: spawn.
            Assert.That(VehicleRecoveryPolicy.SelectRespawnSource(false, -1f, false, -1f, false),
                Is.EqualTo(VehicleRecoveryPolicy.RespawnSource.Spawn));
        }

        [Test]
        public void CreepBand_Speed000To006Kph_CountsAsWedgedAndStuck()
        {
            // Video defect: speed stuck 000-006 km/h on a barrier. 6 km/h =
            // 1.67 m/s must be inside both bands (old: 1.4 m/s / 2.5 km/h).
            Assert.That(AntiWedgePolicy.IsWedged(6f / 3.6f, 0.92f, true, -0.5f), Is.True);
            Assert.That(AntiWedgePolicy.IsWedged(0f, 0.92f, true, -0.5f), Is.True);
            var stuck = VehicleRecoveryPolicy.AdvanceStuckTimer(0f, true, 6f, 0.92f, false, 0.5f);
            Assert.That(stuck, Is.EqualTo(0.5f).Within(.0001f));
            // A single non-qualifying step decays, not erases, the window.
            Assert.That(VehicleRecoveryPolicy.AdvanceStuckTimer(stuck, true, 20f, 0.92f, false, 0.02f),
                Is.GreaterThan(0.4f));
            // Genuinely driving away clears it fast.
            Assert.That(VehicleRecoveryPolicy.AdvanceStuckTimer(stuck, true, 20f, 0.92f, false, 1f),
                Is.EqualTo(0f));
        }

        [Test]
        public void PerchedOnRail_TiltedSupportContact_CountsAsWedged()
        {
            // Rail-top contact (normal mostly up) + ~30 degree tilt + creep
            // + throttle: wedged even though no planar normal opposes drive.
            Assert.That(AntiWedgePolicy.IsPerchedWedged(1f, 0.92f, true, 0.86f), Is.True);
            // Upright on the road: support contact alone is not a wedge.
            Assert.That(AntiWedgePolicy.IsPerchedWedged(1f, 0.92f, true, 1f), Is.False);
            // No drive intent / moving / no contact: not wedged.
            Assert.That(AntiWedgePolicy.IsPerchedWedged(1f, 0.1f, true, 0.86f), Is.False);
            Assert.That(AntiWedgePolicy.IsPerchedWedged(6f, 0.92f, true, 0.86f), Is.False);
            Assert.That(AntiWedgePolicy.IsPerchedWedged(1f, 0.92f, false, 0.86f), Is.False);
        }

        [Test]
        public void ComputeNudge_CarriesPushOffLift_AndEscalates()
        {
            var first = AntiWedgePolicy.ComputeNudge(0f, -1f, 0f, 1f, 1f, 0);
            // Positional depenetration away from the barrier + lift off it.
            Assert.That(first.PushOffZ, Is.LessThan(0f));
            Assert.That(first.PushOffX, Is.GreaterThan(0f));
            Assert.That(first.LiftMeters, Is.GreaterThan(0f));
            var second = AntiWedgePolicy.ComputeNudge(0f, -1f, 0f, 1f, 1f, 1);
            Assert.That(second.VelocityZ, Is.LessThan(first.VelocityZ));
            Assert.That(second.LiftMeters, Is.GreaterThan(first.LiftMeters));
            // Degenerate (perched, no planar normal): still pushes back
            // against the heading instead of doing nothing.
            var perched = AntiWedgePolicy.ComputeNudge(0f, 0f, 0f, 1f, 0f, 0);
            Assert.That(perched.VelocityZ, Is.LessThan(0f));
            Assert.That(perched.LiftMeters, Is.GreaterThan(0f));
        }

        [Test]
        public void UnTilt_GateAndUprightYaw()
        {
            Assert.That(AntiWedgePolicy.ShouldUnTilt(0.86f, 1f, true), Is.True);
            Assert.That(AntiWedgePolicy.ShouldUnTilt(1f, 1f, true), Is.False);
            Assert.That(AntiWedgePolicy.ShouldUnTilt(0.86f, 20f, true), Is.False);
            Assert.That(AntiWedgePolicy.ShouldUnTilt(0.86f, 1f, false), Is.False);
            Assert.That(AntiWedgePolicy.UprightYawDegrees(0f, 1f), Is.EqualTo(0f).Within(.001f));
            Assert.That(AntiWedgePolicy.UprightYawDegrees(1f, 0f), Is.EqualTo(90f).Within(.001f));
            Assert.That(AntiWedgePolicy.UprightYawDegrees(0f, -1f),
                Is.EqualTo(180f).Within(.001f).Or.EqualTo(-180f).Within(.001f));
        }

        [Test]
        public void RespawnTuning_GhostAndRollingStartAreBriefButReal()
        {
            Assert.That(VehicleRecoveryPolicy.PostRecoveryGhostSeconds,
                Is.InRange(1f, 2.5f));
            Assert.That(VehicleRecoveryPolicy.RecoveryRollingSpeedMetersPerSecond,
                Is.InRange(4f, 10f));
            Assert.That(VehicleRecoveryPolicy.StuckPromptAfterSeconds,
                Is.LessThan(VehicleRecoveryPolicy.StuckSecondsBeforeAutoRecovery));
        }
    }
}
