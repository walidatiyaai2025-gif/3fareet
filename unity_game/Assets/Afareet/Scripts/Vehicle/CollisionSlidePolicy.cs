using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Arcade collision response: a wall/car hit must deflect and scrape, never
    /// zero the car's speed. Pure planar math so it is unit-testable without a
    /// physics scene. Inputs are the PRE-impact velocity (captured before the
    /// solver runs) and the contact normal pointing away from the obstacle.
    ///
    /// Why this exists: the old response projected the POST-solve velocity onto
    /// the contact plane. The solver had already removed the into-wall
    /// component, so a head-on or steep hit left ~0 m/s and default 0.6
    /// friction then stuck the car to the wall (speed repeatedly dropping to
    /// 0 in the trial-APK gameplay video).
    /// </summary>
    public static class CollisionSlidePolicy
    {
        /// <summary>Below this closing speed a hit is a nudge; leave physics alone.</summary>
        public const float MinimumImpactSpeedMetersPerSecond = 2.5f;

        /// <summary>Fraction of tangential (scrape) speed kept on impact.</summary>
        public const float TangentialRetention = 0.92f;

        /// <summary>Fraction of into-wall speed returned as a soft rebound.</summary>
        public const float ReboundRatio = 0.14f;

        /// <summary>
        /// Momentum floor: after a real hit the car keeps at least this
        /// fraction of its pre-impact speed, redirected along the scrape
        /// direction (or the car's forward projected on the wall when the hit
        /// was dead head-on and there is no scrape direction).
        /// </summary>
        public const float MinimumRetainedSpeedRatio = 0.38f;

        /// <summary>Per-step tangential retention while scraping along a wall.</summary>
        public const float ScrapeStepRetention = 0.995f;

        /// <summary>Q2 §3: a wall scrape (impact angle &lt;= 22 deg, matching
        /// ImpactClassificationPolicy.ScrapeMaxAngleDegrees) loses only
        /// 5-10% of total speed, i.e. retention stays in this band.</summary>
        public const float ScrapeMinSpeedRetention = 0.90f;
        public const float ScrapeMaxSpeedRetention = 0.95f;
        public const float ScrapeMaxClosingRatio = 0.375f; // sin(22 deg), rounded up

        /// <summary>Sustained scrape bleed, per second (not per physics
        /// step, so it does not scale with the fixed timestep rate).</summary>
        public const float ScrapeRetentionPerSecond = 0.92f;

        /// <summary>Car-to-car: cap on the velocity delta handed to the
        /// other car, so a shove never launches/spins it instantly.
        /// Traffic yields more (solid but forgiving) than a rival.</summary>
        public const float RivalMaxShoveDeltaMetersPerSecond = 7f;
        public const float TrafficMaxShoveDeltaMetersPerSecond = 9f;
        /// <summary>Share of the separating impulse taken by self; traffic
        /// takes the larger share so the player keeps momentum.</summary>
        public const float RivalSelfImpulseShare = 0.5f;
        public const float TrafficSelfImpulseShare = 0.35f;
        /// <summary>Minimum separating speed along the normal after a
        /// vehicle impact, so the pair does not stay interpenetrating.</summary>
        public const float VehicleSeparationSpeedMetersPerSecond = 0.6f;

        public readonly struct SlideResult
        {
            public SlideResult(float velocityX, float velocityZ, bool applied)
            {
                VelocityX = velocityX;
                VelocityZ = velocityZ;
                Applied = applied;
            }

            public float VelocityX { get; }
            public float VelocityZ { get; }
            public bool Applied { get; }
            public float Speed => (float)Math.Sqrt(VelocityX * VelocityX + VelocityZ * VelocityZ);
        }

        public readonly struct VehicleImpactResult
        {
            public VehicleImpactResult(
                float selfVelocityX, float selfVelocityZ,
                float otherVelocityX, float otherVelocityZ,
                float closingSpeedMetersPerSecond, bool applied)
            {
                SelfVelocityX = selfVelocityX;
                SelfVelocityZ = selfVelocityZ;
                OtherVelocityX = otherVelocityX;
                OtherVelocityZ = otherVelocityZ;
                ClosingSpeedMetersPerSecond = closingSpeedMetersPerSecond;
                Applied = applied;
            }

            public float SelfVelocityX { get; }
            public float SelfVelocityZ { get; }
            public float OtherVelocityX { get; }
            public float OtherVelocityZ { get; }
            public float ClosingSpeedMetersPerSecond { get; }
            public bool Applied { get; }
            public float SelfSpeed => (float)Math.Sqrt(
                SelfVelocityX * SelfVelocityX + SelfVelocityZ * SelfVelocityZ);
            public float OtherSpeed => (float)Math.Sqrt(
                OtherVelocityX * OtherVelocityX + OtherVelocityZ * OtherVelocityZ);
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>
        /// Resolve one impact. (forwardX, forwardZ) is the car's planar facing,
        /// used only to pick a deflection direction on a dead head-on hit.
        /// Result speed never exceeds pre-impact speed.
        /// </summary>
        public static SlideResult ResolveImpact(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ,
            float forwardX,
            float forwardZ)
        {
            if (!IsFinite(velocityX) || !IsFinite(velocityZ) ||
                !IsFinite(normalX) || !IsFinite(normalZ) ||
                !IsFinite(forwardX) || !IsFinite(forwardZ))
                return new SlideResult(0f, 0f, false);
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            var speed = (float)Math.Sqrt(velocityX * velocityX + velocityZ * velocityZ);
            if (normalLength <= 0.0001f || speed < MinimumImpactSpeedMetersPerSecond)
                return new SlideResult(velocityX, velocityZ, false);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;

            // Signed speed along the normal: negative means moving into the obstacle.
            var normalSpeed = velocityX * nx + velocityZ * nz;
            if (normalSpeed >= -0.01f)
                return new SlideResult(velocityX, velocityZ, false);

            // Tangential (scrape) component survives almost intact.
            var tangentX = velocityX - normalSpeed * nx;
            var tangentZ = velocityZ - normalSpeed * nz;
            var resultX = tangentX * TangentialRetention - normalSpeed * ReboundRatio * nx;
            var resultZ = tangentZ * TangentialRetention - normalSpeed * ReboundRatio * nz;

            // Momentum floor: steep/head-on hits deflect instead of stopping.
            var floorSpeed = speed * MinimumRetainedSpeedRatio;
            var resultSpeed = (float)Math.Sqrt(resultX * resultX + resultZ * resultZ);
            if (resultSpeed < floorSpeed)
            {
                // Prefer the existing scrape direction; fall back to the car's
                // forward projected onto the wall, then to the rebound normal.
                float dirX, dirZ;
                var tangentLength = (float)Math.Sqrt(tangentX * tangentX + tangentZ * tangentZ);
                if (tangentLength > 0.05f)
                {
                    dirX = tangentX / tangentLength;
                    dirZ = tangentZ / tangentLength;
                }
                else
                {
                    var forwardNormal = forwardX * nx + forwardZ * nz;
                    var projectedX = forwardX - forwardNormal * nx;
                    var projectedZ = forwardZ - forwardNormal * nz;
                    var projectedLength = (float)Math.Sqrt(projectedX * projectedX + projectedZ * projectedZ);
                    if (projectedLength > 0.05f)
                    {
                        dirX = projectedX / projectedLength;
                        dirZ = projectedZ / projectedLength;
                    }
                    else
                    {
                        dirX = nx;
                        dirZ = nz;
                    }
                }

                resultX = dirX * floorSpeed;
                resultZ = dirZ * floorSpeed;
            }

            // Q2 scrape band: a glancing hit must cost 5-10% of TOTAL
            // speed. Tangential-only retention under-counts the loss at
            // the steep end of "scrape" (22 deg lost ~14%), so rescale
            // the (already deflected) result into the band.
            if (-normalSpeed <= speed * ScrapeMaxClosingRatio)
            {
                var scrapeSpeed = (float)Math.Sqrt(resultX * resultX + resultZ * resultZ);
                if (scrapeSpeed > 0.0001f)
                {
                    var target = speed * 0.5f *
                        (ScrapeMinSpeedRetention + ScrapeMaxSpeedRetention);
                    resultX *= target / scrapeSpeed;
                    resultZ *= target / scrapeSpeed;
                }
            }

            return new SlideResult(resultX, resultZ, true);
        }

        /// <summary>
        /// Car-to-car / traffic impact, resolved on RELATIVE velocity.
        /// Treating a moving car like a wall (the old path) made a
        /// 30 m/s rear-end of a 25 m/s car bounce back at the 38% floor
        /// as if the other car were stationary. Here a separating
        /// impulse is split between the pair (traffic yields more),
        /// the other car's shove delta is capped (no launch/instant
        /// spin), tangential speed is kept, and the momentum floor
        /// still guarantees self never stops or stays interpenetrating:
        /// a steep hit deflects/bounces with a separating component.
        /// Normal points away from the other car, toward self.
        /// </summary>
        public static VehicleImpactResult ResolveVehicleImpact(
            float selfVelocityX, float selfVelocityZ,
            float otherVelocityX, float otherVelocityZ,
            float normalX, float normalZ,
            float forwardX, float forwardZ,
            bool forgivingTraffic)
        {
            if (!IsFinite(selfVelocityX) || !IsFinite(selfVelocityZ) ||
                !IsFinite(otherVelocityX) || !IsFinite(otherVelocityZ) ||
                !IsFinite(normalX) || !IsFinite(normalZ) ||
                !IsFinite(forwardX) || !IsFinite(forwardZ))
                return new VehicleImpactResult(
                    IsFinite(selfVelocityX) ? selfVelocityX : 0f,
                    IsFinite(selfVelocityZ) ? selfVelocityZ : 0f,
                    IsFinite(otherVelocityX) ? otherVelocityX : 0f,
                    IsFinite(otherVelocityZ) ? otherVelocityZ : 0f,
                    0f, false);

            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            var selfSpeed = (float)Math.Sqrt(
                selfVelocityX * selfVelocityX + selfVelocityZ * selfVelocityZ);
            if (normalLength <= 0.0001f)
                return new VehicleImpactResult(
                    selfVelocityX, selfVelocityZ,
                    otherVelocityX, otherVelocityZ, 0f, false);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;
            var relativeNormalSpeed =
                (selfVelocityX - otherVelocityX) * nx +
                (selfVelocityZ - otherVelocityZ) * nz;
            var closing = -relativeNormalSpeed;
            if (closing < MinimumImpactSpeedMetersPerSecond)
                return new VehicleImpactResult(
                    selfVelocityX, selfVelocityZ,
                    otherVelocityX, otherVelocityZ,
                    Math.Max(closing, 0f), false);

            // Separating impulse: relative normal speed goes from
            // -closing to at least +separation (soft rebound on top).
            var totalDelta = closing +
                Math.Max(VehicleSeparationSpeedMetersPerSecond,
                    closing * ReboundRatio);
            var selfShare = forgivingTraffic
                ? TrafficSelfImpulseShare : RivalSelfImpulseShare;
            var maxShove = forgivingTraffic
                ? TrafficMaxShoveDeltaMetersPerSecond
                : RivalMaxShoveDeltaMetersPerSecond;
            var otherDelta = Math.Min(totalDelta * (1f - selfShare), maxShove);
            // Whatever the capped shove cannot absorb, self takes, so
            // the pair still separates instead of interpenetrating.
            var selfDelta = totalDelta - otherDelta;

            var resultX = selfVelocityX + selfDelta * nx;
            var resultZ = selfVelocityZ + selfDelta * nz;
            var otherResultX = otherVelocityX - otherDelta * nx;
            var otherResultZ = otherVelocityZ - otherDelta * nz;

            // Momentum floor, as for walls: steep/head-on vehicle hits
            // bounce/deflect, never stop. The deflection direction is
            // blended toward the normal so it also separates.
            var floorSpeed = selfSpeed * MinimumRetainedSpeedRatio;
            var resultSpeed = (float)Math.Sqrt(resultX * resultX + resultZ * resultZ);
            if (selfSpeed >= MinimumImpactSpeedMetersPerSecond &&
                resultSpeed < floorSpeed)
            {
                var wall = ResolveImpact(
                    selfVelocityX, selfVelocityZ, nx, nz, forwardX, forwardZ);
                var dirX = wall.VelocityX;
                var dirZ = wall.VelocityZ;
                var dirLength = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
                if (dirLength <= 0.0001f)
                {
                    dirX = nx;
                    dirZ = nz;
                    dirLength = 1f;
                }
                dirX = dirX / dirLength + 0.5f * nx;
                dirZ = dirZ / dirLength + 0.5f * nz;
                dirLength = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
                resultX = dirX / dirLength * floorSpeed;
                resultZ = dirZ / dirLength * floorSpeed;
            }

            // Never gain speed from a vehicle hit.
            resultSpeed = (float)Math.Sqrt(resultX * resultX + resultZ * resultZ);
            if (resultSpeed > selfSpeed && resultSpeed > 0.0001f)
            {
                resultX *= selfSpeed / resultSpeed;
                resultZ *= selfSpeed / resultSpeed;
            }

            return new VehicleImpactResult(
                resultX, resultZ, otherResultX, otherResultZ, closing, true);
        }

        /// <summary>
        /// While in sustained contact (scraping), strip only the into-wall
        /// component and keep the tangential speed so the car slides along the
        /// wall instead of friction-locking to it.
        /// </summary>
        public static SlideResult ResolveScrape(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ) =>
            ResolveScrape(velocityX, velocityZ, normalX, normalZ, 1f / 50f);

        public static SlideResult ResolveScrape(
            float velocityX,
            float velocityZ,
            float normalX,
            float normalZ,
            float deltaTime)
        {
            if (!IsFinite(velocityX) || !IsFinite(velocityZ) ||
                !IsFinite(normalX) || !IsFinite(normalZ) || !IsFinite(deltaTime))
                return new SlideResult(0f, 0f, false);
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            if (normalLength <= 0.0001f)
                return new SlideResult(velocityX, velocityZ, false);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;
            var normalSpeed = velocityX * nx + velocityZ * nz;
            if (normalSpeed >= 0f)
                return new SlideResult(velocityX, velocityZ, false);

            // Time-based bleed: the old fixed 0.995/step cost ~22%/s at
            // 50 Hz (more at higher rates) while steering into a wall.
            var retention = (float)Math.Pow(
                ScrapeRetentionPerSecond, Math.Max(deltaTime, 0f));
            var tangentX = (velocityX - normalSpeed * nx) * retention;
            var tangentZ = (velocityZ - normalSpeed * nz) * retention;
            return new SlideResult(tangentX, tangentZ, true);
        }
    }
}
