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

            return new SlideResult(resultX, resultZ, true);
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
            float normalZ)
        {
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            if (normalLength <= 0.0001f)
                return new SlideResult(velocityX, velocityZ, false);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;
            var normalSpeed = velocityX * nx + velocityZ * nz;
            if (normalSpeed >= 0f)
                return new SlideResult(velocityX, velocityZ, false);

            var tangentX = (velocityX - normalSpeed * nx) * ScrapeStepRetention;
            var tangentZ = (velocityZ - normalSpeed * nz) * ScrapeStepRetention;
            return new SlideResult(tangentX, tangentZ, true);
        }
    }
}
