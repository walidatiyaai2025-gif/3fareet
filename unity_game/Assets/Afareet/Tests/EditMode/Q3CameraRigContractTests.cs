using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    /// <summary>
    /// Q3-CAMERA-001 contract (NFS instructions section 4): Chase Near/Far +
    /// hood/bumper, speed pull-back, FOV 62 -> 78 at top speed/nitro,
    /// critically-damped follow, corner look-ahead from steering+velocity,
    /// drift lateral offset. Static math only; gate PASS still requires
    /// owner-judged real-device video.
    /// </summary>
    public sealed class Q3CameraRigContractTests
    {
        private static readonly ChaseCameraRigTuning Tuning = ChaseCameraRigTuning.Default;
        private static readonly Vector3 ConfigOffset = new Vector3(0f, 2.9f, -6.2f);

        [Test]
        public void ViewModesCycleNearFarHoodBumper()
        {
            Assert.That(ChaseCameraRigPolicy.NextMode(ChaseCameraViewMode.ChaseNear),
                Is.EqualTo(ChaseCameraViewMode.ChaseFar));
            Assert.That(ChaseCameraRigPolicy.NextMode(ChaseCameraViewMode.ChaseFar),
                Is.EqualTo(ChaseCameraViewMode.Hood));
            Assert.That(ChaseCameraRigPolicy.NextMode(ChaseCameraViewMode.Hood),
                Is.EqualTo(ChaseCameraViewMode.Bumper));
            Assert.That(ChaseCameraRigPolicy.NextMode(ChaseCameraViewMode.Bumper),
                Is.EqualTo(ChaseCameraViewMode.ChaseNear));

            Assert.That(ChaseCameraRigPolicy.IsAttachedView(ChaseCameraViewMode.ChaseNear), Is.False);
            Assert.That(ChaseCameraRigPolicy.IsAttachedView(ChaseCameraViewMode.ChaseFar), Is.False);
            Assert.That(ChaseCameraRigPolicy.IsAttachedView(ChaseCameraViewMode.Hood), Is.True);
            Assert.That(ChaseCameraRigPolicy.IsAttachedView(ChaseCameraViewMode.Bumper), Is.True);
        }

        [Test]
        public void ModeOffsetsAreNearFarHoodBumper()
        {
            var near = ChaseCameraRigPolicy.ResolveModeOffset(
                ChaseCameraViewMode.ChaseNear, ConfigOffset, Tuning);
            var far = ChaseCameraRigPolicy.ResolveModeOffset(
                ChaseCameraViewMode.ChaseFar, ConfigOffset, Tuning);
            var hood = ChaseCameraRigPolicy.ResolveModeOffset(
                ChaseCameraViewMode.Hood, ConfigOffset, Tuning);
            var bumper = ChaseCameraRigPolicy.ResolveModeOffset(
                ChaseCameraViewMode.Bumper, ConfigOffset, Tuning);

            Assert.That(near, Is.EqualTo(ConfigOffset));
            Assert.That(far.z, Is.LessThan(near.z - 1.5f), "Far must sit well behind Near");
            Assert.That(far.y, Is.GreaterThan(near.y), "Far must sit above Near");
            // Hero car: hood top ~0.82-0.88 m, nose z +2.14, roof 1.49 m.
            Assert.That(hood.y, Is.InRange(0.9f, 1.3f));
            Assert.That(hood.z, Is.InRange(0.3f, 1.6f));
            Assert.That(bumper.z, Is.GreaterThan(2.14f), "Bumper must clear the nose");
            Assert.That(bumper.y, Is.InRange(0.3f, 0.9f));
        }

        [Test]
        public void SpeedPullBackStretchesChaseOffsetBackAndUp()
        {
            var rest = ChaseCameraRigPolicy.ResolveOffset(ConfigOffset, 0f, 0.8f, 0.3f);
            var top = ChaseCameraRigPolicy.ResolveOffset(ConfigOffset, 1f, 0.8f, 0.3f);

            Assert.That(rest.z, Is.EqualTo(ConfigOffset.z).Within(0.001f));
            Assert.That(top.z, Is.EqualTo(ConfigOffset.z - 0.8f).Within(0.001f));
            Assert.That(top.y, Is.EqualTo(ConfigOffset.y + 0.3f).Within(0.001f));
        }

        [Test]
        public void FieldOfViewLadderIs62To78AtTopSpeedAndNitro()
        {
            float Resolve(float speed01, bool nitro, bool drift) =>
                ChaseCameraRigPolicy.ResolveFieldOfView(
                    ChaseCameraRigPolicy.NfsNormalFieldOfView,
                    ChaseCameraRigPolicy.NfsTopSpeedFieldOfView,
                    ChaseCameraRigPolicy.NfsTopSpeedFieldOfView,
                    1.5f, speed01, nitro, drift);

            Assert.That(ChaseCameraRigPolicy.NfsNormalFieldOfView, Is.EqualTo(62f));
            Assert.That(ChaseCameraRigPolicy.NfsTopSpeedFieldOfView, Is.EqualTo(78f));
            Assert.That(Resolve(0f, false, false), Is.EqualTo(62f).Within(0.001f));
            Assert.That(Resolve(1f, false, false), Is.EqualTo(78f).Within(0.001f));
            Assert.That(Resolve(0.5f, true, false), Is.EqualTo(78f).Within(0.001f));
            Assert.That(Resolve(1f, true, true), Is.EqualTo(78f).Within(0.001f),
                "Drift boost must never exceed the 78 ceiling");
            Assert.That(Resolve(0.5f, false, false), Is.InRange(62f, 78f));
        }

        [Test]
        public void CriticallyDampedFollowNeverOvershootsAndConverges()
        {
            var target = new Vector3(0f, 2.9f, -6.2f);
            var position = target + new Vector3(3f, 1f, -4f);
            var velocity = Vector3.zero;
            var previousDistance = Vector3.Distance(position, target);

            for (var i = 0; i < 240; i++)
            {
                position = ChaseCameraRigPolicy.CriticallyDampedStep(
                    position, velocity, target, Vector3.zero, 14f, 1f / 60f, out velocity);
                var distance = Vector3.Distance(position, target);
                Assert.That(distance, Is.LessThanOrEqualTo(previousDistance + 0.0001f),
                    "Zeta=1 spring must approach monotonically, never overshoot");
                previousDistance = distance;
            }

            Assert.That(previousDistance, Is.LessThan(0.001f));
        }

        [Test]
        public void CriticallyDampedFollowHasNoSteadyStateLagAtTopSpeed()
        {
            // 48 m/s top speed: the old exponential follow (rate 7) trailed
            // ~6.9 m behind the desired point. Feedforward must hold framing.
            var carVelocity = new Vector3(0f, 0f, 48f);
            var carPosition = Vector3.zero;
            var desired = carPosition + ConfigOffset;
            var position = desired;
            var velocity = carVelocity;

            for (var i = 0; i < 600; i++)
            {
                carPosition += carVelocity * (1f / 60f);
                desired = carPosition + ConfigOffset;
                position = ChaseCameraRigPolicy.CriticallyDampedStep(
                    position, velocity, desired, carVelocity, 14f, 1f / 60f, out velocity);
            }

            Assert.That(Vector3.Distance(position, desired), Is.LessThan(0.01f));
        }

        [Test]
        public void CriticallyDampedFieldOfViewReaches78WithoutOvershoot()
        {
            var fov = 62f;
            var velocity = 0f;
            for (var i = 0; i < 240; i++)
            {
                fov = ChaseCameraRigPolicy.CriticallyDampedStep(
                    fov, velocity, 78f, 10f, 1f / 60f, out velocity);
                Assert.That(fov, Is.LessThanOrEqualTo(78f + 0.0001f));
            }
            Assert.That(fov, Is.EqualTo(78f).Within(0.01f));
        }

        [Test]
        public void CornerLookAheadUsesSteeringAndVelocity()
        {
            // Full right lock at speed looks right; at a standstill it is scaled in.
            var steerFast = ChaseCameraRigPolicy.ResolveLookAheadLateral(1f, 0f, 1f, Tuning);
            var steerSlow = ChaseCameraRigPolicy.ResolveLookAheadLateral(1f, 0f, 0f, Tuning);
            Assert.That(steerFast, Is.EqualTo(Tuning.SteerLookAheadMeters).Within(0.001f));
            Assert.That(steerSlow, Is.GreaterThan(0f));
            Assert.That(steerSlow, Is.LessThan(steerFast));
            Assert.That(ChaseCameraRigPolicy.ResolveLookAheadLateral(-1f, 0f, 1f, Tuning),
                Is.EqualTo(-steerFast).Within(0.001f));

            // Travelling sideways (drift) looks toward the travel direction.
            Assert.That(ChaseCameraRigPolicy.ResolveLookAheadLateral(0f, -8f, 1f, Tuning),
                Is.LessThan(0f));
            Assert.That(ChaseCameraRigPolicy.ResolveLookAheadLateral(0f, 8f, 1f, Tuning),
                Is.GreaterThan(0f));

            // Combined input is hard-clamped.
            Assert.That(ChaseCameraRigPolicy.ResolveLookAheadLateral(1f, 40f, 1f, Tuning),
                Is.EqualTo(Tuning.MaxLookAheadLateralMeters).Within(0.001f));
            Assert.That(ChaseCameraRigPolicy.ResolveLookAheadLateral(-1f, -40f, 1f, Tuning),
                Is.EqualTo(-Tuning.MaxLookAheadLateralMeters).Within(0.001f));
        }

        [Test]
        public void LookAheadDistanceGrowsWithSpeed()
        {
            var rest = ChaseCameraRigPolicy.ResolveLookAheadMeters(6f, 0f, Tuning);
            var top = ChaseCameraRigPolicy.ResolveLookAheadMeters(6f, 1f, Tuning);
            Assert.That(rest, Is.EqualTo(6f).Within(0.001f));
            Assert.That(top, Is.EqualTo(6f + Tuning.SpeedLookAheadExtraMeters).Within(0.001f));
        }

        [Test]
        public void DriftLateralOffsetShiftsAgainstSlipAndClamps()
        {
            // Sliding left of the nose (right-hand drift): camera shifts right,
            // behind the travel direction. Mirror image for a left-hand drift.
            Assert.That(ChaseCameraRigPolicy.ResolveDriftLateralOffset(-6f, 1f, Tuning),
                Is.GreaterThan(0.3f));
            Assert.That(ChaseCameraRigPolicy.ResolveDriftLateralOffset(6f, 1f, Tuning),
                Is.LessThan(-0.3f));

            // Deadzone, blend-off and clamp.
            Assert.That(ChaseCameraRigPolicy.ResolveDriftLateralOffset(1f, 1f, Tuning),
                Is.EqualTo(0f).Within(0.001f));
            Assert.That(ChaseCameraRigPolicy.ResolveDriftLateralOffset(-6f, 0f, Tuning),
                Is.EqualTo(0f).Within(0.001f));
            Assert.That(ChaseCameraRigPolicy.ResolveDriftLateralOffset(-40f, 1f, Tuning),
                Is.EqualTo(Tuning.DriftLateralMaxMeters).Within(0.001f));
        }

        [Test]
        public void LateralSlipSignFollowsCarRight()
        {
            Assert.That(ChaseCameraRigPolicy.LateralSlip(
                new Vector3(5f, 0f, 20f), Vector3.forward), Is.EqualTo(5f).Within(0.001f));
            Assert.That(ChaseCameraRigPolicy.LateralSlip(
                new Vector3(-5f, 0f, 20f), Vector3.forward), Is.EqualTo(-5f).Within(0.001f));
            // Heading east: travelling north is to the car's left.
            Assert.That(ChaseCameraRigPolicy.LateralSlip(
                new Vector3(20f, 0f, 5f), Vector3.right), Is.EqualTo(-5f).Within(0.001f));
        }

        [Test]
        public void LookTargetShiftsLaterallyInHeadingBasis()
        {
            var straight = ChaseCameraRigPolicy.ResolveLookTarget(
                Vector3.zero, Vector3.forward, 10f, 1f, 0f);
            var right = ChaseCameraRigPolicy.ResolveLookTarget(
                Vector3.zero, Vector3.forward, 10f, 1f, 2.5f);
            Assert.That(straight.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(right.x, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(right.z, Is.EqualTo(10f).Within(0.001f));
        }

        [Test]
        public void AttachedMountAndLookPitchWithCar()
        {
            var pitched = Quaternion.Euler(-10f, 0f, 0f); // nose up
            var hood = Tuning.HoodOffset;
            var position = ChaseCameraRigPolicy.ResolveAttachedPosition(
                Vector3.zero, pitched, hood);
            var look = ChaseCameraRigPolicy.ResolveAttachedLookTarget(
                Vector3.zero, pitched, 12f, hood.y, 0f);

            Assert.That(position.y, Is.GreaterThan(hood.y),
                "Rigid mount must rise with car pitch");
            Assert.That(look.y, Is.GreaterThan(hood.y),
                "Attached gaze must pitch with the car, keeping the hood fixed in frame");
            Assert.That(look.z, Is.GreaterThan(10f));
        }

        [Test]
        public void TuningDefaultsAreSane()
        {
            Assert.That(Tuning.PositionSpringOmegaScale, Is.GreaterThan(0f));
            Assert.That(Tuning.LookSpringOmegaScale, Is.GreaterThan(0f));
            Assert.That(Tuning.FieldOfViewSpringOmegaScale, Is.GreaterThan(0f));
            Assert.That(Tuning.SnapDistanceMeters, Is.GreaterThan(10f));
            Assert.That(Tuning.DriftLateralMaxMeters, Is.InRange(0.5f, 2f));
            Assert.That(Tuning.MaxLookAheadLateralMeters, Is.InRange(2f, 5f));
        }
    }
}
