using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Arcade collision response: a wall/car hit must deflect and scrape, never
    /// zero the car's speed. Pure planar math so it is unit-testable without a
    /// physics scene. Inputs are the PRE-impact velocity (captured before the
    /// solver runs) and the contact normal pointing away from the obstacle.
    ///
    /// Playtest-fix tuning (worker2, defect 3): the momentum floor depends on
    /// impact angle and speed instead of one flat ratio, a dead head-on hit
    /// deflects sideways (toward the driver's steer) instead of bouncing
    /// straight back into a wedge loop, and sustained scrape contact gets a
    /// small separation pushback so a nose-in car cannot friction-lock at
    /// 0 m/s (speed repeatedly dropping to 000 in the playtest video). The
    /// only hit allowed to stop the car is a true head-on at parking speed.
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
        /// Momentum floor for a dead head-on hit at speed: the car keeps at
        /// least this fraction of pre-impact speed (times the speed scale in
        /// <see cref="RetainedFloorRatio"/>), redirected along the deflection
        /// direction. Shallower hits keep more.
        /// </summary>
        public const float MinimumRetainedSpeedRatio = 0.34f;

        /// <summary>Momentum floor for a grazing hit (tangential speed dominates anyway).</summary>
        public const float GrazingRetainedSpeedRatio = 0.62f;

        /// <summary>
        /// A true head-on (|normalSpeed|/speed above
        /// <see cref="HeadOnAlignment"/>) slower than this may legitimately
        /// stop the car (parking-speed nudge). Above it the momentum floor
        /// always applies: never hard-zero.
        /// </summary>
        public const float LowSpeedHeadOnStopMetersPerSecond = 5f;
        public const float HeadOnAlignment = 0.92f;

        /// <summary>Per-step tangential retention while scraping along a wall.</summary>
        public const float ScrapeStepRetention = 0.995f;

        /// <summary>
        /// Separation velocity (m/s along the contact normal) during sustained
        /// scrape contact so the body breaks contact instead of friction-locking.
        /// </summary>
        public const float ScrapeSeparationSpeedMetersPerSecond = 0.6f;

        /// <summary>
        /// Tangential speed below which scrape contact counts as nose-in
        /// wedged: push back harder along the normal (anti-wedge).
        /// </summary>
        public const float WedgedTangentialSpeedMetersPerSecond = 1.6f;
        public const float WedgePushbackSpeedMetersPerSecond = 3.0f;

        /// <summary>
        /// Tangential slide speed given to a nose-in wedged car during
        /// sustained contact, along the barrier toward the steer/heading
        /// side. Pushback alone left the nose pointing into the barrier, so
        /// throttle re-pinned it within a step (defect slice 2); sliding
        /// along the barrier is what actually frees it.
        /// </summary>
        public const float WedgeEscapeSpeedMetersPerSecond = 2.6f;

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
        /// Momentum-floor fraction for an impact. headOn01 is
        /// |normalSpeed|/speed (1 = dead head-on, 0 = pure graze). Steeper
        /// hits keep less; faster hits keep a slightly larger fraction so a
        /// high-speed wall kiss still feels like momentum, not a reset.
        /// </summary>
        public static float RetainedFloorRatio(float headOn01, float speedMetersPerSecond)
        {
            var headOn = Clamp01(headOn01);
            var angleRatio = GrazingRetainedSpeedRatio +
                             (MinimumRetainedSpeedRatio - GrazingRetainedSpeedRatio) * headOn;
            var speedScale = 0.9f + 0.1f * Clamp01(speedMetersPerSecond / 30f);
            return angleRatio * speedScale;
        }

        public static SlideResult ResolveImpact(
            float velocityX, float velocityZ,
            float normalX, float normalZ,
            float forwardX, float forwardZ)
        {
            return ResolveImpact(velocityX, velocityZ, normalX, normalZ, forwardX, forwardZ, 0f);
        }

        /// <summary>
        /// Resolve one impact from PRE-impact velocity. (forwardX, forwardZ)
        /// is the car's planar facing; steerInput (-1 left .. 1 right) picks
        /// the deflection side on a dead head-on hit. Result speed never
        /// exceeds pre-impact speed.
        /// </summary>
        public static SlideResult ResolveImpact(
            float velocityX, float velocityZ,
            float normalX, float normalZ,
            float forwardX, float forwardZ,
            float steerInput)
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

            var headOn01 = -normalSpeed / speed;

            // Tangential (scrape) component survives almost intact.
            var tangentX = velocityX - normalSpeed * nx;
            var tangentZ = velocityZ - normalSpeed * nz;
            var resultX = tangentX * TangentialRetention - normalSpeed * ReboundRatio * nx;
            var resultZ = tangentZ * TangentialRetention - normalSpeed * ReboundRatio * nz;

            // True head-on at parking speed: the one hit allowed to stop.
            if (headOn01 >= HeadOnAlignment && speed < LowSpeedHeadOnStopMetersPerSecond)
                return new SlideResult(resultX, resultZ, true);

            // Momentum floor: steep/head-on hits deflect instead of stopping.
            var floorSpeed = speed * RetainedFloorRatio(headOn01, speed);
            var resultSpeed = (float)Math.Sqrt(resultX * resultX + resultZ * resultZ);
            if (resultSpeed < floorSpeed)
            {
                DeflectionDirection(tangentX, tangentZ, nx, nz, forwardX, forwardZ,
                    steerInput, out var dirX, out var dirZ);
                resultX = dirX * floorSpeed;
                resultZ = dirZ * floorSpeed;
            }

            return new SlideResult(resultX, resultZ, true);
        }

        /// <summary>
        /// Sustained contact: strip only the into-wall component, keep the
        /// tangential speed, and add a small separation velocity along the
        /// normal so contact breaks. A nose-in wedge (almost no tangential
        /// speed) gets a stronger pushback so throttle alone can never hold
        /// the car pinned at 0 m/s.
        /// </summary>
        public static SlideResult ResolveScrape(
            float velocityX, float velocityZ, float normalX, float normalZ)
        {
            return ResolveScrape(velocityX, velocityZ, normalX, normalZ, 0f, 0f, 0f);
        }

        /// <summary>
        /// Scrape with heading/steer so a nose-in wedge slides along the
        /// barrier toward the side the driver is steering (or the nose
        /// already points), not just straight back into the throttle.
        /// </summary>
        public static SlideResult ResolveScrape(
            float velocityX, float velocityZ, float normalX, float normalZ,
            float forwardX, float forwardZ, float steerInput)
        {
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            if (normalLength <= 0.0001f)
                return new SlideResult(velocityX, velocityZ, false);

            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;
            var normalSpeed = velocityX * nx + velocityZ * nz;
            if (normalSpeed >= ScrapeSeparationSpeedMetersPerSecond)
                return new SlideResult(velocityX, velocityZ, false);

            var tangentX = (velocityX - normalSpeed * nx) * ScrapeStepRetention;
            var tangentZ = (velocityZ - normalSpeed * nz) * ScrapeStepRetention;
            var tangentSpeed = (float)Math.Sqrt(tangentX * tangentX + tangentZ * tangentZ);
            if (tangentSpeed >= WedgedTangentialSpeedMetersPerSecond)
                return new SlideResult(
                    tangentX + nx * ScrapeSeparationSpeedMetersPerSecond,
                    tangentZ + nz * ScrapeSeparationSpeedMetersPerSecond, true);

            // Nose-in wedge: strong pushback PLUS a slide along the barrier.
            var wallTangentX = -nz;
            var wallTangentZ = nx;
            float side;
            if (Math.Abs(steerInput) > 0.2f &&
                (Math.Abs(forwardX) > 0.0001f || Math.Abs(forwardZ) > 0.0001f))
            {
                var alignment = wallTangentX * forwardZ - wallTangentZ * forwardX;
                side = alignment >= 0f ? Math.Sign(steerInput) : -Math.Sign(steerInput);
            }
            else if (Math.Abs(forwardX) > 0.0001f || Math.Abs(forwardZ) > 0.0001f)
            {
                side = wallTangentX * forwardX + wallTangentZ * forwardZ >= 0f ? 1f : -1f;
            }
            else
            {
                side = tangentX * wallTangentX + tangentZ * wallTangentZ >= 0f ? 1f : -1f;
            }

            return new SlideResult(
                wallTangentX * side * WedgeEscapeSpeedMetersPerSecond +
                nx * WedgePushbackSpeedMetersPerSecond,
                wallTangentZ * side * WedgeEscapeSpeedMetersPerSecond +
                nz * WedgePushbackSpeedMetersPerSecond,
                true);
        }

        /// <summary>
        /// Average several planar contact normals into one unit normal. A
        /// corner wedge touches two walls at once; resolving against only the
        /// first contact slides the car into the second wall. The bisector
        /// normal pushes out of the corner. False when normals cancel out
        /// (crushed between opposite walls) or nothing is usable.
        /// </summary>
        public static bool AggregateNormal(
            float[] normalsX, float[] normalsZ, int count,
            out float normalX, out float normalZ)
        {
            normalX = 0f;
            normalZ = 0f;
            if (normalsX == null || normalsZ == null || count <= 0)
                return false;

            var usable = Math.Min(count, Math.Min(normalsX.Length, normalsZ.Length));
            float sumX = 0f, sumZ = 0f;
            for (var i = 0; i < usable; i++)
            {
                var length = (float)Math.Sqrt(normalsX[i] * normalsX[i] + normalsZ[i] * normalsZ[i]);
                if (length <= 0.0001f)
                    continue;
                sumX += normalsX[i] / length;
                sumZ += normalsZ[i] / length;
            }

            var sumLength = (float)Math.Sqrt(sumX * sumX + sumZ * sumZ);
            if (sumLength <= 0.0001f)
                return false;
            normalX = sumX / sumLength;
            normalZ = sumZ / sumLength;
            return true;
        }

        private static void DeflectionDirection(
            float tangentX, float tangentZ, float nx, float nz,
            float forwardX, float forwardZ, float steerInput,
            out float dirX, out float dirZ)
        {
            // Prefer the existing scrape direction.
            var tangentLength = (float)Math.Sqrt(tangentX * tangentX + tangentZ * tangentZ);
            if (tangentLength > 0.05f)
            {
                dirX = tangentX / tangentLength;
                dirZ = tangentZ / tangentLength;
                return;
            }

            // Dead head-on: slide sideways along the wall toward the driver's
            // steer side, else toward forward projected on the wall, else the
            // car's right. Blend in a little rebound normal to leave the surface.
            var wallTangentX = -nz;
            var wallTangentZ = nx;
            float side;
            if (Math.Abs(steerInput) > 0.2f)
            {
                var rightX = forwardZ;
                var rightZ = -forwardX;
                var alignment = wallTangentX * rightX + wallTangentZ * rightZ;
                side = alignment >= 0f ? Math.Sign(steerInput) : -Math.Sign(steerInput);
            }
            else
            {
                var forwardNormal = forwardX * nx + forwardZ * nz;
                var projectedX = forwardX - forwardNormal * nx;
                var projectedZ = forwardZ - forwardNormal * nz;
                var projectedLength =
                    (float)Math.Sqrt(projectedX * projectedX + projectedZ * projectedZ);
                if (projectedLength > 0.05f)
                {
                    dirX = projectedX / projectedLength;
                    dirZ = projectedZ / projectedLength;
                    return;
                }

                side = 1f;
            }

            var blendX = wallTangentX * side + nx * 0.35f;
            var blendZ = wallTangentZ * side + nz * 0.35f;
            var blendLength = (float)Math.Sqrt(blendX * blendX + blendZ * blendZ);
            dirX = blendX / blendLength;
            dirZ = blendZ / blendLength;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
